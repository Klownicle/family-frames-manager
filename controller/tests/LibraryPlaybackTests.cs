using FamilyFrames;using System.Text.Json;
int checks=0;void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}string Id(int n)=>$"00000000-0000-0000-0000-{n:D12}";
var source=Id(1);var second=Id(2);string collection=Id(500);var now=DateTimeOffset.Parse("2026-12-11T17:00:00Z");
var frame=new Frame{Libraries=[new(){SourceId=source,AlbumIds=[Id(100)]},new(){SourceId=second,AlbumIds=[Id(100)]}],Settings=new(){Order="today",LibraryOverrides=new(){[source]=new(){Order="chronological",Fit="contain",Alignment="top"}}}};
frame.Settings.Validate();Check(LibraryPlayback.Order(frame,source)=="chronological"&&LibraryPlayback.Order(frame,second)=="today","Overrides are source-scoped and Default inherits the main order");
Check(JsonSerializer.Deserialize<FrameSettings>("{}",Security.Json)!.LibraryOverrides.Count==0,"Legacy settings have no overrides");
foreach(var value in new[]{new LibraryPlaybackSettings{Order="today"},new LibraryPlaybackSettings{Fit="stretch"},new LibraryPlaybackSettings{Alignment="center"}}){try{value.Validate();throw new Exception("Invalid override accepted");}catch(ApiException e){Check(e.Status==400,"Only supported override choices accepted");}}
var photos=new[]{new Photo(Id(201),"Album",now.AddDays(-3),null,SourceId:source),new Photo(Id(202),"Album",now.AddDays(-2),null,SourceId:source),new Photo(Id(203),"Album",now,null,SourceId:second)};
var cursor=new OnlinePlaybackRequest(collection,OnlinePlayback.Scope(frame,collection,now),new string('a',32),SourceId:source);
Check(OnlinePlayback.Next(photos,frame,cursor,now)!.Id==Id(201),"Per-library chronological order overrides main Today filtering");
Check(OnlinePlayback.Next(photos,frame,cursor with{After=Id(201)},now)!.Id==Id(202),"Chronological cursor advances within the selected source");
Check(OnlinePlayback.Next(photos,frame,cursor with{SourceId=second},now)!.Id==Id(203),"A default library still follows main Today order");
try{OnlinePlayback.Next(photos,frame,cursor with{SourceId=Id(9)},now);throw new Exception("Unattached source accepted");}catch(ApiException e){Check(e.Status==400,"Playback source must be attached");}
var changed=frame with{Settings=frame.Settings with{LibraryOverrides=new(){[source]=new(){Order="shuffle"}}}};Check(OnlinePlayback.Scope(changed,collection,now)!=cursor.Scope,"Changing effective order invalidates old cursors");
var fitOnly=frame with{Settings=frame.Settings with{LibraryOverrides=new(){[source]=new(){Order="chronological",Fit="cover",Alignment="bottom"}}}};Check(OnlinePlayback.Scope(fitOnly,collection,now)==cursor.Scope,"Fit/alignment do not reshuffle the playback deck");
Check(LibraryPlayback.CursorKey(frame,collection,source,now)==LibraryPlayback.CursorKey(frame,collection,source,now.AddDays(1)),"A chronological library cursor survives a main Today midnight boundary");
Check(LibraryPlayback.CursorKey(frame,collection,second,now)!=LibraryPlayback.CursorKey(frame,collection,second,now.AddDays(1)),"A default Today library starts a new cursor at midnight");
var json=JsonSerializer.Serialize(frame.Settings,Security.Json);Check(JsonSerializer.Deserialize<FrameSettings>(json,Security.Json)!.LibraryOverrides[source].Fit=="contain","Overrides persist with settings");
var request=JsonSerializer.Deserialize<SharedSettingsRequest>("""{"changes":{"libraryOverrides":{}},"expected":{"libraryOverrides":{}}}""",Security.Json)!;Check(SharedSettings.Apply(new Frame(),request).Accepted.Contains("libraryOverrides"),"Device sync accepts the typed override object");
Console.WriteLine($"Passed {checks} library inheritance/selection/order/scope/persistence assertions.");
