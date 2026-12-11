using FamilyFrames;using System.Text.Json;
int checks=0;void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}string Id(int n)=>$"00000000-0000-0000-0000-{n:D12}";
var source=Source.DefaultId;var second=Id(2);string collection=Id(500);var now=DateTimeOffset.Parse("2026-12-11T17:00:00Z");
var legacy=JsonSerializer.Deserialize<LibraryPlaybackSettings>("""{"order":"chronological","alignment":"top","fit":"contain"}""",Security.Json)!;
var frame=new Frame{Libraries=[new(){SourceId=source,AlbumIds=[Id(100)]},new(){SourceId=second,AlbumIds=[Id(100)]}],Settings=new(){Order="today",Timezone="UTC",LibraryOverrides=new(){[source]=legacy}}};
frame.Settings.Validate();Check(frame.Settings.Order=="today"&&legacy.Fit=="contain"&&legacy.Alignment=="top","Legacy order does not change the main order or presentation choices");
Check(!JsonSerializer.Serialize(legacy,Security.Json).Contains("order"),"Obsolete order is absent from public and persisted overrides");
Check(JsonSerializer.Deserialize<FrameSettings>("{}",Security.Json)!.LibraryOverrides.Count==0,"Settings without overrides remain compatible");
foreach(var value in new[]{new LibraryPlaybackSettings{Fit="stretch"},new LibraryPlaybackSettings{Alignment="center"}}){try{value.Validate();throw new Exception("Invalid override accepted");}catch(ApiException e){Check(e.Status==400,"Unsupported presentation choices are rejected");}}
var photos=new[]{new Photo(Id(201),"Album",now.AddDays(-3),null,SourceId:source),new Photo(Id(202),"Album",now.AddDays(-2),null,SourceId:second),new Photo(Id(203),"Album",now,null,SourceId:source)};
var cursor=new OnlinePlaybackRequest(collection,OnlinePlayback.Scope(frame,collection,now),new string('a',32));
Check(OnlinePlayback.Next(photos,frame,cursor,now)!.Id==Id(203),"Global Today excludes old photos despite legacy chronological override");
Check(OnlinePlayback.Next(photos,frame,cursor with{SourceId=second},now)==null,"Legacy scoped requests cannot bypass global Today filtering");
try{OnlinePlayback.Next(photos,frame,cursor with{SourceId=Id(9)},now);throw new Exception("Unattached source accepted");}catch(ApiException e){Check(e.Status==400,"Playback source must be attached");}
var fitOnly=frame with{Settings=frame.Settings with{LibraryOverrides=new(){[source]=new(){Fit="cover",Alignment="bottom"}}}};Check(OnlinePlayback.Scope(fitOnly,collection,now)==cursor.Scope,"Presentation edits do not reshuffle the global deck");
var chrono=frame with{Settings=frame.Settings with{Order="chronological"}};var next=cursor with{Scope=OnlinePlayback.Scope(chrono,collection,now)};
Check(next.Scope!=cursor.Scope,"Main order changes invalidate the previous deck");
Check(OnlinePlayback.Next(photos,chrono,next,now)!.Id==Id(201)&&OnlinePlayback.Next(photos,chrono,next with{After=Id(201)},now)!.Id==Id(202),"Main chronology sorts the combined libraries by capture time");
SharedSettingsResult Apply(Frame f,string changes,string expected)=>SharedSettings.Apply(f,JsonSerializer.Deserialize<SharedSettingsRequest>("{\"changes\":{\"libraryOverrides\":"+changes+"},\"expected\":{\"libraryOverrides\":"+expected+"}}",Security.Json)!);
string Map(string fit,string order)=>"{\""+source+"\":{\"order\":\""+order+"\",\"alignment\":\"top\",\"fit\":\""+fit+"\"}}";
var compatible=Apply(frame,Map("cover","shuffle"),Map("contain","chronological"));Check(compatible.Accepted.Contains("libraryOverrides")&&compatible.Frame.Settings.LibraryOverrides[source].Fit=="cover","Older clients can update presentation using legacy expected fields");
var noOp=Apply(frame,Map("contain","shuffle"),Map("contain","chronological"));Check(noOp.Frame.ConfigVersion==frame.ConfigVersion&&noOp.Accepted.Contains("libraryOverrides"),"An obsolete order-only change is a no-op");
var conflict=Apply(frame,Map("cover","shuffle"),Map("default","chronological"));Check(conflict.Conflicted.Contains("libraryOverrides")&&conflict.Frame.Settings.LibraryOverrides[source].Fit=="contain","Real presentation conflicts remain protected");
var root=Path.Combine(Path.GetTempPath(),"library-presentation-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);try{
var db=new Database();db.Sources.Add(new Source{Id=source});db.Sources.Add(new Source{Id=second});db.Frames.Add(frame);var state=JsonSerializer.Serialize(db,Security.Json).Replace("\"alignment\":\"top\"","\"order\":\"chronological\",\"alignment\":\"top\"");File.WriteAllText(Path.Combine(root,"state.json"),state);
var store=new StateStore(root);Check(store.Frame(frame.Id).Settings.LibraryOverrides[source].Fit=="contain"&&store.Frame(frame.Id).Settings.Order=="today","Legacy state loads with global order and retained presentation");store.Change(d=>true);string saved=File.ReadAllText(Path.Combine(root,"state.json"));Check(!saved.Contains("\"order\":\"chronological\"")&&store.Frame(frame.Id).Libraries!.Length==2,"State save retires old order fields while retaining library choices");
}finally{Directory.Delete(root,true);}
Console.WriteLine($"Passed {checks} presentation-only inheritance/global-order/compatibility/persistence assertions.");
