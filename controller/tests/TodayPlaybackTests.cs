using FamilyFrames;

int checks=0;void Check(bool value,string why){checks++;if(!value)throw new Exception(why);}
string Id(int n)=>$"00000000-0000-0000-0000-{n:D12}";
Photo P(int id,string? date)=>new(Id(id),"Camera",date is null?null:DateTimeOffset.Parse(date),null);
var frame=new Frame{Id=Id(100),AlbumIds=[Id(200)],Settings=new(){Order="today",Timezone="America/New_York",MaxCachePhotos=2}};
frame.Settings.Validate();string collection=Id(300);var now=DateTimeOffset.Parse("2026-12-07T17:00:00Z");
var before=P(1,"2026-12-07T04:59:59Z");var midnight=P(2,"2026-12-07T05:00:00Z");var morning=P(3,"2026-12-07T09:30:00-05:00");var late=P(4,"2026-12-08T04:59:59Z");var tomorrow=P(5,"2026-12-08T05:00:00Z");var lastYear=P(6,"2025-12-07T14:00:00Z");var unknown=P(7,null);
Check(!OnlinePlayback.CurrentDay(before,frame,now)&&OnlinePlayback.CurrentDay(midnight,frame,now),"Midnight is inclusive in frame zone, preceding second is excluded");
Check(OnlinePlayback.CurrentDay(late,frame,now)&&!OnlinePlayback.CurrentDay(tomorrow,frame,now),"Next midnight is exclusive despite crossing UTC date");
Check(!OnlinePlayback.CurrentDay(lastYear,frame,now)&&!OnlinePlayback.CurrentDay(unknown,frame,now),"Today excludes prior years and unknown capture dates");
var library=new DayLibrary{Photos=[tomorrow,morning,lastYear,late,midnight,before,unknown]};var assigned=await CachePolicy.Eligible(frame,library,CancellationToken.None);var playable=assigned.Playable(frame,collection,now);
Check(playable.Length==3&&assigned.Select(frame,collection,now).Length==2,"Full Today pool is independent of unchanged offline count");
Check(assigned.Select(frame,collection,now).Select(p=>p.Id).SequenceEqual(assigned.Select(frame with{Settings=frame.Settings with{Order="shuffle"}},collection,now).Select(p=>p.Id)),"Selecting Today preserves stable random offline sample");
OnlinePlaybackRequest Request(string? after=null)=>new(collection,OnlinePlayback.Scope(frame,collection,now),new string('a',32),after);
var first=OnlinePlayback.Next(playable,frame,Request(),now)!;Check(first.Id==midnight.Id,"Today begins with earliest capture");
Check(OnlinePlayback.Next(playable,frame,Request(first.Id),now)!.Id==morning.Id,"Today advances in capture order");
var wrapped=OnlinePlayback.Next(playable,frame,Request(late.Id),now);Check(wrapped!.Id==midnight.Id&&OnlinePlayback.Wrapped(playable,frame,Request(late.Id),wrapped),"End of day collection loops to first without shuffling");
var uploadedLater=P(8,"2026-12-07T23:59:59-05:00");Check(OnlinePlayback.Next([..playable,uploadedLater],frame,Request(late.Id),now)!.Id==uploadedLater.Id,"New later capture is discovered after previous end rather than resetting the sequence");
var oldUpload=lastYear with{AddedAt=now};Check(!OnlinePlayback.CurrentDay(oldUpload,frame,now),"Uploading an old photo today does not change its capture date");
Check(OnlinePlayback.Next([before,lastYear,unknown],frame,Request(),now)==null,"Empty day does not fall back to earlier photos");
Check(OnlinePlayback.Next([morning],frame,Request(morning.Id),now)!.Id==morning.Id,"One-photo day stays playable");
var hidden=frame with{HiddenCollectionId=collection,HiddenPhotos=new(){[morning.Id]=now},CacheSkipCollectionId=collection,CacheSkippedPhotos=[midnight.Id]};Check(assigned.Playable(hidden,collection,now).Single().Id==late.Id,"Hidden and skipped photos remain excluded");
Check(OnlinePlayback.Scope(frame,collection,now)!=OnlinePlayback.Scope(frame,collection,DateTimeOffset.Parse("2026-12-08T05:00:00Z")),"Local midnight invalidates prior-day cursors");
Check(OnlinePlayback.Scope(frame,collection,now)!=OnlinePlayback.Scope(frame with{Settings=frame.Settings with{Timezone="UTC"}},collection,now),"Zone changes invalidate Today scope even on same calendar date");
foreach(var pair in new[]{("2026-03-08T05:00:00Z","2026-03-09T03:59:59Z","2026-03-09T04:00:00Z"),("2026-11-01T04:00:00Z","2026-11-02T04:59:59Z","2026-11-02T05:00:00Z")}){
 var at=DateTimeOffset.Parse(pair.Item1);Check(OnlinePlayback.CurrentDay(P(50,pair.Item1),frame,at)&&OnlinePlayback.CurrentDay(P(51,pair.Item2),frame,at)&&!OnlinePlayback.CurrentDay(P(52,pair.Item3),frame,at),"DST day follows local calendar boundaries rather than fixed 24 hours");
}
Check(OnlinePlayback.SequenceRevision(playable)==OnlinePlayback.SequenceRevision(playable.Reverse().ToArray()),"Metadata enumeration order does not invalidate prefetch");
Check(OnlinePlayback.SequenceRevision(playable)!=OnlinePlayback.SequenceRevision([midnight,morning,uploadedLater]),"Same-count upload/removal changes sequence revision");
var directory = Directory.CreateTempSubdirectory();
try
{
    var tracker = new LatestPlayback(directory.FullName);
    var a = morning with { AddedAt = now.AddDays(-1) };
    var b = lastYear with { AddedAt = now };
    var c = before with { AddedAt = now.AddYears(-3) };
    var watch = frame with { Settings = frame.Settings with { Order = "latest", AlternateLibraries = "daily" } };
    async Task<Photo[]> Poll(params Photo[] members)
    {
        var snapshot = await CachePolicy.Eligible(watch, new DayLibrary { Photos = members }, CancellationToken.None);
        return tracker.Observe(watch, collection, snapshot, () => {});
    }
    Check((await Poll(a,b)).Single() == b, "First poll uses upload time, never capture date");
    Check((await Poll(b,a)).Single() == b, "Reordering unchanged membership never advances");
    Check((await Poll(b,c)).SequenceEqual(new[]{ c,b }), "Older upload added later wins even at equal counts, prior still eligible");
    tracker = new LatestPlayback(directory.FullName);
    Check((await Poll(c,b)).First() == c, "Manager restart preserves addition order");
    Check((await Poll(b)).Single() == b, "Removed winner immediately loses eligibility");
    Check((await Poll(b,a,c)).First() == a, "Simultaneous arrivals use upload time");
    watch = watch with { CacheSkipCollectionId = collection, CacheSkippedPhotos = [a.Id] };
    Check((await Poll(b,a,c)).First() == c, "Skip excludes the failed preview");
    watch = watch with { DisabledSourceIds = [watch.SourceId] };
    Check((await Poll(a,b,c)).Length == 0, "Disabled source is never displayed");
    var source = Id(999);
    watch = watch with { Libraries = [new() { SourceId=source, AlbumIds=[Id(200)], ManagedUploads=true }],
        DisabledSourceIds = [], AlbumIds=[FrameLibraries.ScopedId(source,Id(200))],
        Settings = watch.Settings with { LatestAlbum = source + "~" + Id(200) } };
    Check((await Poll(b)).Single() == b, "Scoped album matches the selected library");
    watch = watch with { Settings = watch.Settings with { LatestAlbum = source + "~managed-uploads" } };
    Check((await Poll(b)).Length == 0, "Selected uploads never fall through to another album");
    watch = watch with { AlbumIds = [FrameLibraries.ScopedId(source,"managed-uploads")] };
    Check((await Poll(b)).Single() == b, "Scoped camera uploads are supported");
    tracker.Forget(watch.Id);
    var cfg = new Microsoft.Extensions.Configuration.ConfigurationManager();
    cfg["Frame:ImmichUrl"] = "https://fixture.invalid";
    using var sameBatch = new ImmichLibrary(cfg, "synthetic", new SameBatchHandler(Id(1), Id(99)));
    var mapped = await sameBatch.AlbumPhotos(Id(200), CancellationToken.None);
    Check(mapped[0].TakenAt == mapped[1].TakenAt && mapped[0].AddedAt == mapped[1].AddedAt,
        "Identical upload timestamps and midnight calendar dates in a batch");
    Check((await Poll(mapped)).First().Id == Id(99), "Full file instant breaks calendar-date ties in Immich metadata");
    tracker.Forget(watch.Id);
    var tied = b with { AddedAt = now, TakenAt = midnight.TakenAt };
    var fireplace = tied with { Id = Id(1), CaptureInstant = now.AddMinutes(-30) };
    var gift = tied with { Id = Id(99), CaptureInstant = now };
    Check((await Poll(fireplace,gift)).First() == gift, "Same upload and local day use file instant before ID or position");
    Check((await Poll(gift,fireplace)).First() == gift, "Capture instant survives list reordering");
    gift = gift with { CaptureInstant = fireplace.CaptureInstant };
    Check((await Poll(gift,fireplace)).First() == fireplace, "Identical timestamps use ascending original asset ID even if server order is descending");
    var newScan = tied with { Id = Id(77), CaptureInstant = now.AddYears(-50), AddedAt = now.AddDays(-2) };
    Check((await Poll(gift,fireplace,newScan)).First() == newScan, "Newly observed album addition still wins over a newer capture");
    tracker.Forget(watch.Id);
    // Simulate a mobile day grid with an exact 31-way tie. The frame IDs are deliberately
    // reversed to catch a comparison against scoped IDs instead of the original Immich IDs.
    var day = Enumerable.Range(1,31).Select(n => tied with {
        OriginalId = Id(n), Id = Id(1000-n), SourceId = source, CaptureInstant = now
    }).ToArray();
    watch = watch with { Settings = watch.Settings with { LatestAlbum = "" } };
    Check((await Poll(day.Reverse().ToArray())).First() == day[0], "All libraries pick the first mobile example in an exact import tie");
    tracker = new LatestPlayback(directory.FullName);
    Check((await Poll(day[10..].Concat(day[..10]).ToArray())).First() == day[0], "Tie is stable after restart and reordered API results");
    var laterCapture = day[15] with { CaptureInstant = now.AddMilliseconds(1) };
    day[15] = laterCapture;
    Check((await Poll(day)).First() == laterCapture, "Any later capture beats the tie rule");
    day[20] = day[20] with { AddedAt = now.AddMilliseconds(1) };
    Check((await Poll(day)).First() == day[20], "Any later upload beats capture and the tie rule");
    Check((await Poll([..day,newScan])).First() == newScan, "A newly observed old scan outranks an existing import");
    tracker.Forget(watch.Id);
    Check(!directory.EnumerateFiles().Any(), "Removing the frame clears its local membership file");
}
finally { directory.Delete(true); }
Console.WriteLine($"Passed {checks} Today and Latest Only assertions.");

sealed class DayLibrary:IPhotoLibrary{
 public Photo[] Photos {get;init;}=[];public bool Configured=>true;public string Mode=>"fixtures";
 public Task<Album[]> Albums(CancellationToken ct)=>Task.FromResult(Array.Empty<Album>());
 public Task<Photo[]> AlbumPhotos(string id,CancellationToken ct)=>Task.FromResult(Photos);
 public Task<Photo?> Photo(string id,CancellationToken ct,bool fresh=false)=>Task.FromResult(Photos.FirstOrDefault(p=>p.Id==id));
 public Task<Media> Preview(string id,CancellationToken ct)=>throw new NotSupportedException();
}

sealed class SameBatchHandler(string first, string second) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        static object Asset(string id, string fileCreatedAt) => new {
            id, type = "IMAGE", createdAt = "2026-12-25T18:48:47.083Z",
            localDateTime = "2026-12-25T00:00:00Z", fileCreatedAt
        };
        object body = request.Method == HttpMethod.Post
            ? new { assets = new { items = new[] { Asset(first,"2026-12-25T11:20:00Z"), Asset(second,"2026-12-25T16:40:00Z") }, nextPage = (string?)null } }
            : new { albumName = "Holiday" };
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            { Content = System.Net.Http.Json.JsonContent.Create(body) });
    }
}
