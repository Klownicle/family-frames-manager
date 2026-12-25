using FamilyFrames;using System.Net;using System.Text.Json;using System.IO.Compression;using System.Security.Cryptography;
int checks=0;void Check(bool condition,string why){checks++;if(!condition)throw new Exception(why);}
var directory=Path.Combine(Path.GetTempPath(),"family-frames-github-"+Guid.NewGuid());Directory.CreateDirectory(directory);
try{
 var store=new StateStore(directory);var catalog=new ReleaseCatalog(store);var now=DateTimeOffset.UtcNow;var handler=new FakeGitHub();using var client=new HttpClient(handler);using var mirror=new GitHubReleaseMirror(store,catalog,client,()=>now);
 await mirror.Check(default);Check(handler.Requests==0,"Disabled source makes no outbound calls");
 await mirror.Check(default,true);Check(handler.Requests>0&&store.Snapshot().Releases.Count==1,"Manual check works with automatic polling off");now=now.AddMinutes(2);
 foreach(string repo in new[]{"https://evil.test/repo","owner/../x","owner/ repo","owner/repo?x=1"})try{new GitHubReleaseSettings{Repository=repo}.Validate();throw new Exception("Expected invalid repo");}catch(ApiException){checks++;}
 store.Change(db=>{db.ReleaseSource=new(){Enabled=true};return true;});await mirror.Check(default);Check(mirror.Status.Error is null&&store.Snapshot().Releases.Count==1,"Imports stable manifest and verified local APK");var first=store.Snapshot().Releases.Single();Check(!first.Approved&&first.SourceRepository=="klownicle/family-frame-android","New release is pending and source attributed");Check(ReleaseCatalog.Offer(store.Snapshot(),new Frame()) is null,"Pending releases never offered");
 Check(!handler.Credentials&&handler.Hosts.All(h=>h is "api.github.com" or "github.com"),"No credentials and only expected outbound hosts");
 int before=handler.Requests;await mirror.Check(default);Check(handler.Requests==before,"Background checks coalesce within minute");await mirror.Check(default,true);Check(handler.Requests>before,"Explicit manual check bypasses background cooldown");
 first=catalog.Approve(first.Id);Check(first.Approved&&ReleaseCatalog.Offer(store.Snapshot(),new Frame())?.Id==first.Id,"Approval opens normal device offer");Check(catalog.Approve(first.Id).ApprovedAt==first.ApprovedAt,"Approval retry idempotent");
 handler.Version=33;now=now.AddMinutes(61);await mirror.Check(default);var second=store.Snapshot().Releases.Single(r=>r.VersionCode==33);Check(!second.Approved&&ReleaseCatalog.Offer(store.Snapshot(),new Frame())?.Id==first.Id,"Newer pending release cannot supersede approved release");
 var testFrame = new Frame { Id = Guid.NewGuid().ToString(), UpdatePinned = true, ReleaseId = second.Id, TestReleaseId = second.Id };
 store.Change(db => { db.Frames.Add(testFrame); return true; });
 var restored = new StateStore(directory).Snapshot();
 Check(ReleaseCatalog.Offer(restored, restored.Frames.Single())?.Id == second.Id, "Test pin survives restart");
 Check(ReleaseCatalog.Offer(restored, testFrame with { TestReleaseId = null }) is null, "Legacy pending pin stays inactive");
 Check(ReleaseCatalog.Offer(restored, testFrame with { TestReleaseId = first.Id }) is null, "Test permission cannot move to another APK");
 Check(ReleaseCatalog.Offer(restored, testFrame with { UpdatePinned = false })?.Id == first.Id, "Unpinned frames only follow approved builds");
 Check(!restored.Releases.Single(r => r.Id == second.Id).Approved, "Test pin leaves global approval unchanged");
 catalog.Approve(second.Id);Check(ReleaseCatalog.Offer(store.Snapshot(),new Frame())?.Id==second.Id,"Follower sees newest approved");Check(ReleaseCatalog.Offer(store.Snapshot(),new Frame{UpdatePinned=true,ReleaseId=first.Id})?.Id==first.Id,"Explicit pin retained");
 var reopened=new StateStore(directory);Check(reopened.Snapshot().Releases.All(r=>r.Approved)&&reopened.Snapshot().ReleaseSource.Enabled,"Approval and source persist through restart");
 handler.BadHash=true;handler.Version=34;now=now.AddMinutes(61);await mirror.Check(default);Check(store.Snapshot().Releases.Count==2&&mirror.Status.Error is not null,"Hash mismatch rejects APK, preserves prior copies");handler.BadHash=false;
 handler.Draft=true;now=now.AddMinutes(61);await mirror.Check(default);Check(store.Snapshot().Releases.Count==2,"Draft excluded");handler.Draft=false;handler.Prerelease=true;now=now.AddMinutes(61);await mirror.Check(default);Check(store.Snapshot().Releases.Count==2,"Prerelease excluded");handler.Prerelease=false;
 handler.EvilRedirect=true;now=now.AddMinutes(61);await mirror.Check(default);Check(store.Snapshot().Releases.Count==2&&!handler.Hosts.Contains("evil.test")&&mirror.Status.Error is not null,"Off-host redirect rejected before request");handler.EvilRedirect=false;
 handler.Fail=true;now=now.AddMinutes(61);await mirror.Check(default);Check(mirror.Status.Error is not null&&File.Exists(Path.Combine(store.ReleaseDirectory,first.Id+".apk")),"Offline GitHub keeps local copy");handler.Fail=false;
 byte[] conflicting=FakeGitHub.Apk(99);try{await catalog.Add(conflicting,first.VersionCode,first.VersionName,default);throw new Exception("Expected version collision");}catch(ApiException e){Check(e.Status==409,"Immutable version collision rejected");}
 Check(!Directory.GetFiles(store.ReleaseDirectory,"*.tmp").Any(),"No abandoned staging files");
 var pending=await catalog.Add(FakeGitHub.Apk(35),35,"0.6.35",default);store.Change(db=>{db.Policy=db.Policy with{ReleaseRetention=1};ManagerPolicy.Prune(db);return true;});Check(store.Snapshot().Releases.Any(r=>r.Id==second.Id)&&store.Snapshot().Releases.Any(r=>r.Id==pending.Id),"Latest approved copy protected while newer pending release occupies retention window");
 using var evil=JsonDocument.Parse("{\"browser_download_url\":\"https://evil.test/a.apk\"}");try{GitHubReleaseMirror.AssetUrl(evil.RootElement,"klownicle/family-frame-android");throw new Exception("Expected URL rejection");}catch(InvalidDataException){checks++;}
 Console.WriteLine($"Passed {checks} GitHub mirroring, integrity, approval, persistence, pinning and outage checks.");
}finally{Directory.Delete(directory,true);}
sealed class FakeGitHub:HttpMessageHandler {
 public int Requests,Version=32;public bool Credentials,BadHash,Draft,Prerelease,EvilRedirect,Fail;public HashSet<string> Hosts=[];
 public static byte[] Apk(int code){using var m=new MemoryStream();using(var z=new ZipArchive(m,ZipArchiveMode.Create,true)){foreach(var name in new[]{"AndroidManifest.xml","classes.dex"}){var entry=z.CreateEntry(name);entry.LastWriteTime=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);using var w=new StreamWriter(entry.Open());w.Write("synthetic "+code);}}return m.ToArray();}
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){Requests++;Hosts.Add(request.RequestUri!.Host);Credentials|=request.Headers.Authorization is not null||request.Headers.Any(h=>h.Key.StartsWith("x-frame-",StringComparison.OrdinalIgnoreCase));if(Fail)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));string version="0.6."+Version;string prefix="https://github.com/klownicle/family-frame-android/releases/download/v"+version+"/";byte[] apk=Apk(Version);string hash=Convert.ToHexString(SHA256.HashData(apk)).ToLowerInvariant();string manifest=JsonSerializer.Serialize(new{version,versionCode=Version,artifact="Family-Frame.apk",sha256=BadHash?new string('0',64):hash,bytes=apk.Length});
  string json=request.RequestUri.Host=="api.github.com"?JsonSerializer.Serialize(new[]{new{draft=Draft,prerelease=Prerelease,tag_name="v"+version,assets=new[]{new{name="release-manifest.json",size=manifest.Length,browser_download_url=prefix+"release-manifest.json"},new{name="Family-Frame.apk",size=apk.Length,browser_download_url=prefix+"Family-Frame.apk"}}}}):manifest;
  if(EvilRedirect&&request.RequestUri.Host=="github.com")return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found){Headers={Location=new Uri("https://evil.test/payload")}});
  return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=request.RequestUri.AbsolutePath.EndsWith(".apk")?new ByteArrayContent(apk):new StringContent(json)});
 }
}
