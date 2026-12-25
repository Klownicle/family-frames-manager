using System.IO.Compression;
using System.Security.Cryptography;

namespace FamilyFrames;

public sealed class ReleaseCatalog(StateStore store)
{
    public const int MaxBytes=64*1024*1024;
    public static Release? Offer(Database db, Frame frame)
    {
        if (!frame.UpdatePinned)
            return db.Releases.Where(r => r.Approved).OrderByDescending(r => r.VersionCode).FirstOrDefault();
        return db.Releases.FirstOrDefault(r => r.Id == frame.ReleaseId &&
            (r.Approved || r.Id == frame.TestReleaseId));
    }
    public Release Approve(string id)
    {
        lock(store.ReleaseGate)return store.Change(db=>{int i=db.Releases.FindIndex(r=>r.Id==id);if(i<0)throw new ApiException(404,"Release not found.");if(!File.Exists(Path.Combine(store.ReleaseDirectory,id+".apk")))throw new ApiException(409,"The local APK copy is unavailable; synchronize it again before approval.");return db.Releases[i]=db.Releases[i] with{Approved=true,ApprovedAt=db.Releases[i].ApprovedAt??DateTimeOffset.UtcNow};});
    }
    public async Task<Release> Add(byte[] bytes,int versionCode,string versionName,CancellationToken ct,string? repository=null,string? tag=null,string? sourceUrl=null,GitHubReleaseSettings? expected=null)
    {
        if(versionCode<=0||string.IsNullOrWhiteSpace(versionName)||versionName.Length>80||versionName.Any(char.IsControl)||bytes.Length>MaxBytes)throw new ApiException(400,"Invalid release version or size.");
        try{using var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);if(zip.Entries.Count>20000||zip.GetEntry("AndroidManifest.xml") is null||zip.GetEntry("classes.dex") is null)throw new InvalidDataException();}
        catch(InvalidDataException){throw new ApiException(400,"Release must be an Android APK. The device verifies package, version and signing certificate before install.");}
        string sha=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();var release=new Release(Guid.NewGuid().ToString(),versionCode,versionName,sha,bytes.LongLength,DateTimeOffset.UtcNow){SourceRepository=repository,SourceTag=tag,SourceUrl=sourceUrl};
        string stage=Path.Combine(store.ReleaseDirectory,release.Id+".tmp"),path=Path.Combine(store.ReleaseDirectory,release.Id+".apk");bool committed=false;
        try{
            await using(var file=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,FileOptions.WriteThrough|FileOptions.Asynchronous)){await file.WriteAsync(bytes,ct);await file.FlushAsync(ct);file.Flush(true);}ct.ThrowIfCancellationRequested();
            lock(store.ReleaseGate){
                if(expected is not null&&store.Snapshot().ReleaseSource!=expected)throw new ApiException(409,"Release source changed during synchronization.");
                var existing=store.Snapshot().Releases.FirstOrDefault(r=>r.VersionCode==versionCode);
                if(existing is not null){if(existing.Sha256!=sha||existing.SizeBytes!=bytes.LongLength||existing.VersionName!=versionName)throw new ApiException(409,"This version code already identifies a different APK; publish a higher version code.");
                    if(!File.Exists(Path.Combine(store.ReleaseDirectory,existing.Id+".apk")))File.Move(stage,Path.Combine(store.ReleaseDirectory,existing.Id+".apk"));
                    if(repository is null)return existing;
                    return store.Change(db=>{int i=db.Releases.FindIndex(r=>r.Id==existing.Id);return db.Releases[i]=db.Releases[i] with{SourceRepository=repository,SourceTag=tag,SourceUrl=sourceUrl};});}
                File.Move(stage,path);var removed=store.Change(db=>{if(expected is not null&&db.ReleaseSource!=expected)throw new ApiException(409,"Release source changed during synchronization.");db.Releases.Add(release);var old=ManagerPolicy.Prune(db);if(old.Any(r=>r.Id==release.Id))throw new ApiException(400,"Build is older than the retained release window.");return old;});committed=true;
                foreach(var old in removed)try{File.Delete(Path.Combine(store.ReleaseDirectory,old.Id+".apk"));}catch(IOException){}
            }
            return release;
        }finally{if(File.Exists(stage))File.Delete(stage);if(!committed&&File.Exists(path))File.Delete(path);}
    }
}
