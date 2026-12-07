using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FamilyFrames;

public sealed record GitHubReleaseSettings
{
    public bool Enabled {get;init;}
    public string Repository {get;init;}="klownicle/family-frame-android";
    public int CheckIntervalMinutes {get;init;}=60;
    public void Validate(){if(Repository is null||!Regex.IsMatch(Repository,@"^[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9._-]{0,99}$")||CheckIntervalMinutes is <15 or >1440)throw new ApiException(400,"Use owner/repository and a check interval of15–1440 minutes.");}
}
public sealed record GitHubMirrorStatus(bool Checking,DateTimeOffset? LastCheckedAt,DateTimeOffset? LastSuccessAt,string? Error,int Imported,int Discovered);
public sealed record GitHubApk(int VersionCode,string VersionName,string Artifact,string Sha256,long Bytes,string Tag,string ReleaseUrl,Uri AssetUrl);

/// <summary>Public GitHub releases only. No PAT, frame token or Immich key is sent upstream.</summary>
public sealed class GitHubReleaseMirror : BackgroundService
{
    readonly StateStore store;readonly ReleaseCatalog catalog;readonly HttpClient client;readonly bool ownsClient;readonly SemaphoreSlim gate=new(1);
    readonly Func<DateTimeOffset> now;GitHubMirrorStatus status=new(false,null,null,null,0,0);
    public GitHubReleaseMirror(StateStore store,ReleaseCatalog catalog):this(store,catalog,new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(90)},()=>DateTimeOffset.UtcNow){ownsClient=true;}
    public GitHubReleaseMirror(StateStore store,ReleaseCatalog catalog,HttpClient client,Func<DateTimeOffset> now){this.store=store;this.catalog=catalog;this.client=client;this.now=now;}
    public GitHubMirrorStatus Status=>Volatile.Read(ref status);
    protected override async Task ExecuteAsync(CancellationToken ct){while(!ct.IsCancellationRequested){var config=store.Snapshot().ReleaseSource;if(config.Enabled&&(Status.LastCheckedAt is null||Status.LastCheckedAt<=now().AddMinutes(-config.CheckIntervalMinutes)))await Check(ct);await Task.Delay(TimeSpan.FromSeconds(15),ct);}}
    public async Task<GitHubMirrorStatus> Check(CancellationToken ct,bool manual=false)
    {
        if(!await gate.WaitAsync(0,ct))return Status;
        try{
            var config=store.Snapshot().ReleaseSource;config.Validate();if(!config.Enabled&&!manual)return Status;
            if(!manual&&Status.LastCheckedAt>now().AddMinutes(-1))return Status;
            status=status with{Checking=true,LastCheckedAt=now(),Imported=0,Discovered=0,Error=null};
            try{
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromMinutes(3));var token=deadline.Token;
                byte[] bytes=await Fetch(new Uri("https://api.github.com/repos/"+config.Repository+"/releases?per_page=30"),1024*1024,null,token);
                using var list=JsonDocument.Parse(bytes);if(list.RootElement.ValueKind!=JsonValueKind.Array)throw new InvalidDataException();
                var found=new List<GitHubApk>();int rejected=0;
                foreach(var release in list.RootElement.EnumerateArray().Take(30)){
                    if(release.GetProperty("draft").GetBoolean()||release.GetProperty("prerelease").GetBoolean())continue;
                    try{
                        string tag=release.GetProperty("tag_name").GetString()??"";if(tag.Length>100||tag.Any(char.IsControl))throw new InvalidDataException();
                        var assets=release.GetProperty("assets").EnumerateArray().ToArray();var manifests=assets.Where(a=>a.GetProperty("name").GetString()=="release-manifest.json").ToArray();if(manifests.Length==0)continue;if(manifests.Length!=1)throw new InvalidDataException();
                        var manifestUrl=AssetUrl(manifests[0],config.Repository);byte[] manifest=await Fetch(manifestUrl,256*1024,config.Repository,token);using var document=JsonDocument.Parse(manifest);
                        var apk=Parse(document.RootElement,assets,config.Repository,tag);found.Add(apk);
                    }catch(Exception e)when(e is InvalidDataException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException){rejected++;}
                }
                int imported=0;foreach(var apk in found.OrderByDescending(x=>x.VersionCode).Take(store.Snapshot().Policy.ReleaseRetention)){
                    var snapshot=store.Snapshot();var existing=snapshot.Releases.FirstOrDefault(r=>r.VersionCode==apk.VersionCode);
                    if(existing is null&&snapshot.Releases.Count>=snapshot.Policy.ReleaseRetention&&apk.VersionCode<snapshot.Releases.OrderByDescending(r=>r.VersionCode).Take(snapshot.Policy.ReleaseRetention).Last().VersionCode)continue;
                    if(existing is not null&&(existing.Sha256!=apk.Sha256||existing.SizeBytes!=apk.Bytes||existing.VersionName!=apk.VersionName)){rejected++;continue;}
                    if(existing is not null&&File.Exists(Path.Combine(store.ReleaseDirectory,existing.Id+".apk"))){
                        string local;await using(var file=File.OpenRead(Path.Combine(store.ReleaseDirectory,existing.Id+".apk")))local=Convert.ToHexString(await SHA256.HashDataAsync(file,token)).ToLowerInvariant();
                        if(local==apk.Sha256){lock(store.ReleaseGate)store.Change(db=>{if(db.ReleaseSource!=config)throw new ApiException(409,"Release source changed.");int i=db.Releases.FindIndex(r=>r.Id==existing.Id);if(i>=0)db.Releases[i]=db.Releases[i] with{SourceRepository=config.Repository,SourceTag=apk.Tag,SourceUrl=apk.ReleaseUrl};return true;});continue;}
                        // A corrupt stored file is never approved or silently served as a verified copy.
                        throw new InvalidDataException();
                    }
                    byte[] payload=await Fetch(apk.AssetUrl,ReleaseCatalog.MaxBytes,config.Repository,token);
                    if(payload.LongLength!=apk.Bytes||Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant()!=apk.Sha256){rejected++;continue;}
                    await catalog.Add(payload,apk.VersionCode,apk.VersionName,token,config.Repository,apk.Tag,apk.ReleaseUrl,config);imported++;
                }
                status=status with{Checking=false,LastSuccessAt=now(),Imported=imported,Discovered=found.Count,Error=rejected>0?$"Skipped {rejected} release(s) with invalid or conflicting metadata. Existing verified copies remain available.":null};
            }catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
            catch(Exception e)when(e is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException or InvalidOperationException or FormatException or KeyNotFoundException or ApiException or IOException){status=status with{Checking=false,Error="GitHub synchronization could not complete. Check the public repository, network and GitHub rate limits. Existing local APKs remain available."};}
            return Status;
        }finally{if(Status.Checking)status=status with{Checking=false};gate.Release();}
    }
    public static GitHubApk Parse(JsonElement manifest,JsonElement[] assets,string repo,string tag)
    {
        int code=manifest.GetProperty("versionCode").GetInt32();string name=manifest.GetProperty("version").GetString()??"",artifact=manifest.GetProperty("artifact").GetString()??"",sha=manifest.GetProperty("sha256").GetString()??"";long size=manifest.GetProperty("bytes").GetInt64();
        if(code<=0||!Regex.IsMatch(name,@"^[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9.-]+)?$")||name.Length>80||!Regex.IsMatch(artifact,@"^[A-Za-z0-9][A-Za-z0-9._-]{0,150}\.apk$")||!Regex.IsMatch(sha,"^[a-f0-9]{64}$")||size is <1 or >ReleaseCatalog.MaxBytes)throw new InvalidDataException();
        if(manifest.TryGetProperty("package",out var package)&&package.GetString()!="com.klownicle.familyframe")throw new InvalidDataException();
        var matching=assets.Where(a=>a.GetProperty("name").GetString()==artifact).ToArray();if(matching.Length!=1)throw new InvalidDataException();var asset=matching[0];if(asset.GetProperty("size").GetInt64()!=size)throw new InvalidDataException();
        if(asset.TryGetProperty("digest",out var digest)&&digest.ValueKind==JsonValueKind.String&&digest.GetString()!="sha256:"+sha)throw new InvalidDataException();
        return new(code,name,artifact,sha,size,tag,"https://github.com/"+repo+"/releases/tag/"+Uri.EscapeDataString(tag),AssetUrl(asset,repo));
    }
    public static Uri AssetUrl(JsonElement asset,string repo){var url=new Uri(asset.GetProperty("browser_download_url").GetString()??"",UriKind.Absolute);if(url.Scheme!="https"||url.Host!="github.com"||url.Port!=443||url.UserInfo.Length>0||!url.AbsolutePath.StartsWith("/"+repo+"/releases/download/",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();return url;}
    async Task<byte[]> Fetch(Uri uri,int maximum,string? repo,CancellationToken ct)
    {
        for(int redirect=0;redirect<5;redirect++){
            if(uri.Scheme!="https"||uri.Port!=443||uri.UserInfo.Length>0||!(repo is null?uri.Host=="api.github.com":uri.Host=="github.com"&&uri.AbsolutePath.StartsWith("/"+repo+"/releases/download/",StringComparison.OrdinalIgnoreCase)||uri.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))throw new InvalidDataException();
            using var request=new HttpRequestMessage(HttpMethod.Get,uri);request.Headers.UserAgent.ParseAdd("FamilyFrames-ReleaseMirror/0.6");if(repo is null){request.Headers.Accept.ParseAdd("application/vnd.github+json");request.Headers.Add("X-GitHub-Api-Version","2026-03-10");}
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308){if(response.Headers.Location is null)throw new InvalidDataException();uri=new Uri(uri,response.Headers.Location);continue;}
            response.EnsureSuccessStatusCode();if(response.Content.Headers.ContentLength>maximum)throw new InvalidDataException();using var stream=await response.Content.ReadAsStreamAsync(ct);using var result=new MemoryStream();byte[] buffer=new byte[81920];int n;while((n=await stream.ReadAsync(buffer,ct))>0){if(result.Length+n>maximum)throw new InvalidDataException();result.Write(buffer,0,n);}return result.ToArray();
        }
        throw new InvalidDataException();
    }
    public override void Dispose(){base.Dispose();if(ownsClient)client.Dispose();gate.Dispose();}
}
