using FamilyFrames;
using System.Text.Json;

int checks=0;void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
string Id(int n)=>$"00000000-0000-0000-0000-{n:D12}";
var libraries=Enumerable.Range(1,3).Select(i=>new LibrarySelection{SourceId=Id(i),AlbumIds=[Id(100)]}).ToArray();
var now=DateTimeOffset.Parse("2026-12-07T17:00:00Z");string collection=Id(500);
var frame=new Frame{Libraries=libraries,AlbumIds=[Id(100)],Settings=new(){AlternateLibraries="daily",Timezone="America/New_York"}};
Check(JsonSerializer.Deserialize<FrameSettings>("{}",Security.Json)!.AlternateLibraries=="off","Existing settings migrate to mixed playback");
foreach(string mode in new[]{"off","daily","weekly","monthly"})(frame.Settings with{AlternateLibraries=mode}).Validate();
try{(frame.Settings with{AlternateLibraries="yearly"}).Validate();throw new Exception("Bad interval accepted");}catch(ApiException e){Check(e.Status==400,"Invalid interval rejected");}
var daily=LibraryRotation.Describe(frame,now);Check(daily.ActiveSourceId==Id(2),"Golden daily vector December7 chooses second library");
Check(daily.NextChangeAt==DateTimeOffset.Parse("2026-12-08T05:00:00Z"),"Daily next change is frame-local midnight");
Check(LibraryRotation.Describe(frame,now.AddDays(1)).ActiveSourceId==Id(3)&&LibraryRotation.Describe(frame,now.AddDays(2)).ActiveSourceId==Id(1),"Daily cycle covers libraries rather than mixing");
Check(LibraryRotation.Describe(frame with{Libraries=libraries.Reverse().ToArray()},now).Key==daily.Key,"Reordering attached libraries does not change the cycle");
foreach(var pair in new[]{("weekly",Id(1),"2026-12-14T05:00:00Z"),("monthly",Id(3),"2027-01-01T05:00:00Z")}){
 var f=frame with{Settings=frame.Settings with{AlternateLibraries=pair.Item1}};var r=LibraryRotation.Describe(f,now);Check(r.ActiveSourceId==pair.Item2&&r.NextChangeAt==DateTimeOffset.Parse(pair.Item3),"Golden weekly/monthly vector and next calendar boundary");
 Check(LibraryRotation.Describe(f,now.AddDays(1)).ActiveSourceId==r.ActiveSourceId,"Weekly/monthly remains on same library within period");
}
var monthly=frame with{Settings=frame.Settings with{AlternateLibraries="monthly"}};Check(LibraryRotation.Describe(monthly,DateTimeOffset.Parse("2027-01-01T05:00:00Z")).ActiveSourceId==Id(1)&&LibraryRotation.Describe(monthly,DateTimeOffset.Parse("2027-02-01T05:00:00Z")).ActiveSourceId==Id(2),"Monthly cycles across year boundary");
Check(LibraryRotation.Describe(frame with{DisabledSourceIds=[Id(2)]},now).ActiveSourceId!=Id(2),"Locally disabled library cannot become active");
Check(LibraryRotation.Describe(frame with{Libraries=[libraries[0]]},now.AddDays(50)).ActiveSourceId==Id(1),"Single library remains the sole source");
Check(LibraryRotation.Describe(frame with{DisabledSourceIds=libraries.Select(s=>s.SourceId).ToArray()},now).ActiveSourceId=="","No enabled library fails closed");
Check(LibraryRotation.Describe(frame with{Libraries=[new(){SourceId=Id(9)}]},now).EligibleSourceIds.Length==0,"Unshared attached library does not consume a rotation slot");
foreach(var pair in new[]{("2026-03-08T05:00:00Z","2026-03-09T04:00:00Z"),("2026-11-01T04:00:00Z","2026-11-02T05:00:00Z")})Check(LibraryRotation.Describe(frame,DateTimeOffset.Parse(pair.Item1)).NextChangeAt==DateTimeOffset.Parse(pair.Item2),"DST calendar days use actual local midnight");
var photos=Enumerable.Range(1,3).Select(i=>new Photo(Id(i+200),"Album",now,null,SourceId:Id(i))).ToArray();var lib=new RotationLibrary(photos);var assigned=await CachePolicy.Eligible(frame,lib,default);
Check(assigned.Playable(frame,collection,now).Single().SourceId==Id(2),"Online pool only includes active library");
Check(assigned.Select(frame,collection,now).Select(p=>p.Id).SequenceEqual(assigned.Select(frame with{Settings=frame.Settings with{AlternateLibraries="off"}},collection,now).Select(p=>p.Id)),"Rotation never resamples main offline cache");
var request=new OnlinePlaybackRequest(collection,OnlinePlayback.Scope(frame,collection,now),new string('a',32));Check(OnlinePlayback.Next(photos,frame,request,now)!.SourceId==Id(2),"Playback endpoint selector cannot select inactive library");
try{OnlinePlayback.Next(photos,frame,request,now.AddDays(1));throw new Exception("Stale period allowed");}catch(ApiException e){Check(e.Status==409,"Period transition invalidates in-flight cursor/media scope");}
Check(OnlinePlayback.Scope(frame,collection,now)!=OnlinePlayback.Scope(frame,collection,now.AddDays(1)),"Rotation scope changes at period boundary");
var hidden=frame with{HiddenCollectionId=collection,HiddenPhotos=new(){[photos[1].Id]=now}};Check(assigned.Playable(hidden,collection,now).Length==0,"Empty active library does not fall back to another library");
var today=frame with{Settings=frame.Settings with{Order="today"}};Check(assigned.Playable(today,collection,now).Single().SourceId==Id(2),"Today and library rotation compose without mixing");
Console.WriteLine($"Passed {checks} calendar library-rotation/cache/scope assertions.");

sealed class RotationLibrary(Photo[] photos):IPhotoLibrary{
 public bool Configured=>true;public string Mode=>"fixtures";public Task<Album[]> Albums(CancellationToken ct)=>Task.FromResult(Array.Empty<Album>());
 public Task<Photo[]> AlbumPhotos(string id,CancellationToken ct)=>Task.FromResult(photos);
 public Task<Photo?> Photo(string id,CancellationToken ct,bool fresh=false)=>Task.FromResult(photos.FirstOrDefault(p=>p.Id==id));
 public Task<Media> Preview(string id,CancellationToken ct)=>throw new NotSupportedException();
}
