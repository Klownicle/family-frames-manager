using FamilyFrames;

int checks=0;void Check(bool value,string why){checks++;if(!value)throw new Exception(why);}
string Id(int n)=>$"00000000-0000-0000-0000-{n:D12}";
string collection=Id(9000),seed=new('a',32);var now=new DateTimeOffset(2026,12,7,12,0,0,TimeSpan.Zero);
var photos=Enumerable.Range(1,1001).Select(i=>new Photo(Id(i),"Album",now.AddDays(-i%100),"Test")).ToArray();
var frame=new Frame{Id=Id(5000),Settings=new(){MaxCachePhotos=5,Order="shuffle",Timezone="UTC"}};
OnlinePlaybackRequest Request(string? after=null,string? previous=null)=>new(collection,OnlinePlayback.Scope(frame,collection,now),seed,after,Previous:previous);
string? after=null;var seen=new HashSet<string>();
while(true){var next=OnlinePlayback.Next(photos,frame,Request(after),now);if(next is null)break;Check(seen.Add(next.Id),"Shuffle must not repeat inside a full-library cycle");after=next.Id;}
Check(seen.Count==1001,"All 1001 assigned photos play although offline target is five");
string previous=after!;after=null;seen.Clear();for(int i=0;i<1001;i++){var next=OnlinePlayback.Next(photos,frame,Request(after,previous),now)!;Check(next!=null&&seen.Add(next.Id),"Pivot cycle still visits every photo exactly once");if(i==0)Check(next!.Id!=previous,"A new cycle avoids an immediate boundary repeat");after=next!.Id;}
Check(after==previous&&OnlinePlayback.Next(photos,frame,Request(after,previous),now)==null,"Cycle pivot is last rather than excluded");
Check(OnlinePlayback.Next(photos.Reverse().ToArray(),frame,Request(),now)?.Id==OnlinePlayback.Next(photos,frame,Request(),now)?.Id,"Upstream enumeration order does not change seeded shuffle");
var first=OnlinePlayback.Next(photos,frame,Request(),now)!;Check(OnlinePlayback.Next(photos.Where(p=>p.Id!=first.Id).ToArray(),frame,Request(first.Id),now)!=null,"Removal of shuffle cursor does not stall playback");
void Reject(OnlinePlaybackRequest request,int status){try{OnlinePlayback.Next(photos,frame,request,now);throw new Exception("Invalid cursor accepted");}catch(ApiException e){Check(e.Status==status,"Invalid cursor fails with expected status");}}
Reject(Request() with {Scope="stale"},409);Reject(Request() with {Seed="bad"},400);Reject(Request() with {After="not-an-id"},400);Reject(Request() with {Lane="day"},400);
frame=frame with{Settings=frame.Settings with{Order="chronological"}};after=null;DateTimeOffset? last=null;for(int i=0;i<photos.Length;i++){var next=OnlinePlayback.Next(photos,frame,Request(after),now)!;Check(last is null||next.TakenAt>=last,"Chronological visits full collection in capture order");last=next.TakenAt;after=next.Id;}
frame=frame with{Settings=frame.Settings with{Order="on-this-day"}};var dayRequest=Request() with{Lane="day"};Check(OnlinePlayback.Next(photos,frame,dayRequest,now)!.TakenAt!.Value.Day==7,"Day lane selects today's month/day");Check(OnlinePlayback.Next(photos,frame,dayRequest with{Lane="other"},now)!.TakenAt!.Value.Day!=7,"Fallback lane excludes day matches");
Check(OnlinePlayback.Scope(frame,collection,now)!=OnlinePlayback.Scope(frame,collection,now.AddDays(1)),"Day mix scope changes at frame-local date boundary");
frame=frame with{Settings=frame.Settings with{Order="shuffle"}};Check(OnlinePlayback.Scope(frame,collection,now)==OnlinePlayback.Scope(frame,collection,now.AddDays(1)),"Ordinary shuffle is not reset by midnight");
Check(OnlinePlayback.Scope(frame,collection,now)!=OnlinePlayback.Scope(frame with{CacheSelectionSeed="changed"},collection,now),"Assignment reshuffle invalidates online scope");
Console.WriteLine($"Passed {checks} full-library no-repeat/cursor/order assertions.");
