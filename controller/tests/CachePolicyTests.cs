using FamilyFrames;
using System.Text.Json;

int checks = 0;
void Check(bool condition, string description) { checks++; if (!condition) throw new Exception(description); }
void Reject(Action action, string description)
{
    try { action(); } catch (ApiException error) when (error.Status == 400) { checks++; return; }
    throw new Exception(description);
}
DateTimeOffset Day(int day) => new(2026, 1, day, 0, 0, 0, TimeSpan.Zero);
var budget = new FrameSettings();
Check(budget.CacheBudgetBytes == 536870912, "Default budget remains 512 MiB");
Check(JsonSerializer.Deserialize<FrameSettings>("{}", Security.Json)!.CacheBudgetBytes == budget.CacheBudgetBytes, "Missing field migrates to default budget");
foreach (long value in new[] { FrameSettings.MinCacheBudgetBytes, FrameSettings.MaxCacheBudgetBytes })
    (budget with { CacheBudgetBytes = value }).Validate();
Check(true, "Budget bounds accepted");
foreach (long value in new[] { -1L, 0L, FrameSettings.MinCacheBudgetBytes - 1, FrameSettings.MaxCacheBudgetBytes + 1 })
    Reject(() => (budget with { CacheBudgetBytes = value }).Validate(), "Budget outside bounds rejected");

new Heartbeat().Validate(); Check(true, "Legacy heartbeat with no storage fields remains valid");
var telemetry = new Heartbeat { StorageTotalBytes = 10L << 30, StorageAvailableBytes = 2L << 30, PhotoBytes = 512L << 20, PhotoStagingBytes = 3L << 20, CacheBudgetBytes = budget.CacheBudgetBytes, CacheState = "ready" };
telemetry.Validate(); Check(true, "Coherent storage sample accepted");
(telemetry with { StorageAvailableBytes = 128L << 20, PhotoBytes = 2L << 30, CacheBudgetBytes = 64L << 20, CacheState = "storage-limited" }).Validate();
Check(true, "Real pressure/over-budget report remains visible; controller does not fabricate compliance with client floor");
foreach (string state in new[] { "ready", "syncing", "budget-limited", "storage-limited", "error", "unknown" }) (telemetry with { CacheState = state }).Validate();
Check(true, "Defined cache states accepted");
Reject(() => (telemetry with { StorageAvailableBytes = -1 }).Validate(), "Negative free rejected");
Reject(() => (telemetry with { PhotoBytes = -1 }).Validate(), "Negative photos rejected");
Reject(() => (telemetry with { PhotoStagingBytes = -1 }).Validate(), "Negative staging rejected");
Reject(() => (telemetry with { StorageTotalBytes = -1 }).Validate(), "Negative total rejected");
Reject(() => (telemetry with { CacheBudgetBytes = 1 }).Validate(), "Invalid effective budget rejected");
Reject(() => (telemetry with { CacheState = "all-good" }).Validate(), "Unknown state rejected");
Reject(() => (telemetry with { StorageAvailableBytes = telemetry.StorageTotalBytes + 1 }).Validate(), "Available above total rejected");
Reject(() => (telemetry with { PhotoBytes = 9L << 30 }).Validate(), "Photos plus free above total rejected");
Reject(() => (telemetry with { PhotoStagingBytes = 8L << 30 }).Validate(), "Staging plus photos plus free above total rejected");
Reject(() => (telemetry with { PhotoBytes = long.MaxValue, PhotoStagingBytes = long.MaxValue }).Validate(), "Overflow values fail closed");

var times = CachePolicy.AssignmentTimes(["a", "legacy"], ["a", "legacy", "b"], new Dictionary<string, DateTimeOffset> { ["a"] = Day(2), ["removed"] = Day(1) }, Day(10), false);
Check(times.Count == 2 && times["a"] == Day(2) && times["b"] == Day(10), "New assignment stamped once, existing time preserved");
Check(!times.ContainsKey("legacy") && !times.ContainsKey("removed"), "Legacy baseline unstamped; obsolete stamp removed");
var repeated = CachePolicy.AssignmentTimes(["a", "legacy", "b"], ["b", "legacy", "a"], times, Day(11), false);
Check(repeated.Count == times.Count && repeated.All(pair => times[pair.Key] == pair.Value), "Unchanged/reordered assignments do not churn stamps");
Check(CachePolicy.AssignmentTimes(["a"], ["a"], times, Day(12), true)["a"] == Day(12), "Same asset ID on a changed source gets new assignment stamp");
Check(CachePolicy.AssignmentTimes(["a"], [], times, Day(12), true).Count == 0, "Revocation/source clear removes stamp state");
Check(CachePolicy.AssignmentTimes(["a"], ["a"], null, Day(12), false).Count == 0, "Null legacy maps migrate without inventing a sharing date");

var library = new FakeLibrary();
var old = new Photo("old", "Old album", Day(1).AddYears(-50), "old", Day(1));
var recent = new Photo("recent", "Old album", Day(1).AddYears(-60), "new upload", Day(8));
var newest = new Photo("newest", "Old album", Day(2).AddYears(-60), "newest upload", Day(13));
library.Assets = new() { [old.Id] = old, [recent.Id] = recent, [newest.Id] = newest };
library.AlbumsById = new() { ["existing"] = [recent, newest], ["added"] = [old, recent] };
var frame = new Frame { AlbumIds = ["existing", "added"], Settings = new() { MaxCachePhotos = 3 } };
frame = frame with { CacheSelectionSeed = "fixed-test-seed" };
var baseline = await CachePolicy.Select(frame, library, default);
Check(baseline.Length == 3 && baseline.Select(p => p.Id).Distinct().Count() == 3, "Unique union of overlapping album photos");
var repeatedSelection = await CachePolicy.Select(frame, library, default);
Check(baseline.SequenceEqual(repeatedSelection), "Repeated polls preserve random selection and ranking");
var changedDates = new FakeLibrary { AlbumsById = library.AlbumsById.ToDictionary(p => p.Key, p => p.Value.Select(photo => photo with { AddedAt = Day(20), TakenAt = Day(21) }).ToArray()), Assets = library.Assets };
Check((await CachePolicy.Select(frame, changedDates, default)).Select(p=>p.Id).SequenceEqual(baseline.Select(p=>p.Id)), "Dates do not bias random membership/order");
var direct = await CachePolicy.Select(frame with { PhotoIds = ["old"] }, library, default);
Check(direct.Select(p=>p.Id).SequenceEqual(baseline.Select(p=>p.Id)), "Direct share and duplicate album membership do not increase sampling weight");
Check((await CachePolicy.Select(frame with { Settings = frame.Settings with { Order = "chronological" } }, library, default)).SequenceEqual(baseline), "Playback setting does not alter cached sample");
Check((await CachePolicy.Select(frame with { Settings = frame.Settings with { MaxCachePhotos = 1 } }, library, default)).Single() == baseline[0], "Count change keeps ranking prefix without reshuffle");
Check(CachePolicy.NextSelectionSeed(frame,frame.SourceId,["added","existing"],[]) == frame.CacheSelectionSeed, "Reorder/no-op preserves seed");
Check(CachePolicy.NextSelectionSeed(frame,frame.SourceId,["added"],[]) != frame.CacheSelectionSeed, "Album removal rotates seed");
Check(CachePolicy.NextSelectionSeed(frame,frame.SourceId,["added","existing","new"],[]) != frame.CacheSelectionSeed, "Album addition rotates seed");
Check(CachePolicy.NextSelectionSeed(frame,frame.SourceId,frame.AlbumIds,["old"]) != frame.CacheSelectionSeed, "Direct-photo assignment change rotates seed");
Check(CachePolicy.NextSelectionSeed(frame,"another-source",frame.AlbumIds,[]) != frame.CacheSelectionSeed, "Source change rotates seed");
Check(CachePolicy.NextSelectionSeed(frame,frame.SourceId,["new"],[]) != CachePolicy.NextSelectionSeed(frame,frame.SourceId,["new"],[]), "Separate edits get independent random seeds");
var pool = Enumerable.Range(0,2000).Select(i => new Photo("asset-"+i,"album",Day(1),null)).ToArray();
library.AlbumsById["large"] = pool;
var large = frame with { AlbumIds=["large"], Settings=new() { MaxCachePhotos=500 } };
var sample = await CachePolicy.Select(large,library,default);
Check(sample.Length==500 && sample.Select(p=>p.Id).Distinct().Count()==500, "Sample is 500 unique photos from 2000");
var skipped = large with { CacheSkipCollectionId="collection", CacheSkippedPhotos=[sample[0].Id] };
var skippedBase = await CachePolicy.Select(large,library,default,"collection");
skipped = skipped with { CacheSkippedPhotos=[skippedBase[0].Id] };
var replacedSample = await CachePolicy.Select(skipped,library,default,"collection");
Check(replacedSample.Length==500 && !replacedSample.Any(p=>p.Id==skippedBase[0].Id), "Remove one candidate fills its slot from the eligible pool");
Check(replacedSample.Select(p=>p.Id).Intersect(skippedBase.Select(p=>p.Id)).Count()==499, "One removal preserves the other 499 cached choices");
var otherBase=await CachePolicy.Select(large,library,default,"other-collection");
var otherSkipped=await CachePolicy.Select(skipped,library,default,"other-collection");
Check(otherBase.SequenceEqual(otherSkipped), "Cache exclusions are scoped to the source collection");
var nextSample = await CachePolicy.Select(large with { CacheSelectionSeed="another-test-seed" },library,default);
Check(sample.Select(p=>p.Id).Intersect(nextSample.Select(p=>p.Id)).Count() < 400, "New seed produces a substantially fresh sample, allowing normal overlap");
Check(!sample.Select(p=>p.Id).SequenceEqual(pool.Take(500).Select(p=>p.Id)), "Sampling is not upstream album order");
var legacyFrame = frame with { CacheSelectionSeed="" };
var legacyFirst=await CachePolicy.Select(legacyFrame,library,default); var legacySecond=await CachePolicy.Select(legacyFrame,library,default); Check(legacyFirst.SequenceEqual(legacySecond), "Legacy missing seed uses stable frame identity");
frame = frame with { PhotoAssignedAt=new() { ["old"]=Day(15) }, AlbumAssignedAt=new() { ["added"]=Day(14) } };

// Round-trip old persisted state without budget or assignment maps, and new state
var memories = new FakeLibrary { AlbumsById = new() { ["memories"] = [
    new Photo("jan1-old",null,Day(1).AddYears(-30),null), new Photo("jan1-new",null,Day(1).AddYears(-1),null),
    new Photo("jan2",null,Day(2),null), new Photo("unknown-date",null,null,null)] } };
var memoryFrame = frame with { AlbumIds=["memories"], PhotoIds=[], Settings=new() { Order="on-this-day", Timezone="America/New_York" } };
memoryFrame.Settings.Validate();
var memoryPool = await CachePolicy.Eligible(memoryFrame,memories,default);
var localJan1=Day(2).AddHours(2); // Jan 1, 21:00 in New York.
var matching=memoryPool.Select(memoryFrame,"memories",localJan1, legacyDaySelection:true);
Check(matching.Length==2 && matching.All(p=>p.TakenAt!.Value.Month==1&&p.TakenAt.Value.Day==1), "On This Day uses the frame timezone and includes any capture year");
Check(memoryPool.Select(memoryFrame,"memories",localJan1, legacyDaySelection:true).SequenceEqual(matching), "Matching-day sample stays stable while polled");
Check(memoryPool.Select(memoryFrame,"memories",Day(3).AddHours(12),legacyDaySelection:true).Length==4, "No matching dates falls back to all eligible days including unknown dates");
Check(memoryPool.Select(memoryFrame,"memories",Day(2).AddHours(12),legacyDaySelection:true).Single().Id=="jan2", "New local day selects its matching photos without an assignment edit");
Check(memoryPool.Select(memoryFrame with { Settings=memoryFrame.Settings with { MaxCachePhotos=1 } },"memories",localJan1, legacyDaySelection:true).Length==1, "Matching-day selection respects the photo count limit");
var noJan1=memoryFrame with { HiddenCollectionId="memories", HiddenPhotos=new() { ["jan1-old"]=Day(1),["jan1-new"]=Day(1) } };
Check(memoryPool.Select(noJan1,"memories",localJan1, legacyDaySelection:true).Length==2, "Hidden matching-day photos cannot defeat any-day fallback or reappear");

var baselinePool=memoryPool.Select(memoryFrame,"memories",localJan1);
Check(baselinePool.Length==4,"Playback date mode does not replace the main cached pool");
Check(memoryPool.Select(memoryFrame with {Settings=memoryFrame.Settings with{Order="shuffle"}},"memories",localJan1).SequenceEqual(baselinePool),"Switching date mode preserves random main sample");
var supplemental=memoryPool.TodayBuffer(memoryFrame,"memories",[],localJan1);
Check(supplemental.Length==2&&supplemental.All(p=>p.TakenAt!.Value.Day==1),"Supplemental online buffer contains only this-day matches");
Check(memoryPool.TodayBuffer(memoryFrame,"memories",baselinePool,localJan1).Length==0,"Main cache matches are not downloaded into the supplemental buffer twice");
Check(memoryPool.TodayBuffer(memoryFrame with{Settings=memoryFrame.Settings with{OnThisDayBufferPhotos=0}},"memories",[],localJan1).Length==0,"Zero-prefetch mode fetches no supplemental images");

// Round-trip old persisted state without budget or assignment maps, and new state
// with stamps, exercises real serializer defaults rather than mirroring constants.
var legacy = JsonSerializer.Deserialize<Database>("{\"schemaVersion\":2,\"frames\":[{\"id\":\"legacy\",\"settings\":{\"fit\":\"contain\"},\"albumAssignedAt\":null}]}", Security.Json)!;
Check(legacy.Frames[0].Settings.CacheBudgetBytes == budget.CacheBudgetBytes && legacy.Frames[0].Settings.Fit == "contain", "Old persisted frame gains budget without changing explicit Fit");
var restored = JsonSerializer.Deserialize<Frame>(JsonSerializer.Serialize(frame, Security.Json), Security.Json)!;
Check(restored.PhotoAssignedAt!["old"] == Day(15) && restored.AlbumAssignedAt!["added"] == Day(14), "Assignment ordering persists across restart");
string publicJson = JsonSerializer.Serialize(frame.Public(), Security.Json);
Check(!publicJson.Contains("AssignedAt", StringComparison.OrdinalIgnoreCase) && !publicJson.Contains("CacheSelectionSeed", StringComparison.OrdinalIgnoreCase), "Private assignment stamps not exposed in admin frames");
Console.WriteLine($"Passed {checks} cache budget, telemetry, retention and migration assertions. No network/device calls.");

sealed class FakeLibrary : IPhotoLibrary
{
    public bool Configured => true;
    public string Mode => "fixtures";
    public Dictionary<string, Photo> Assets { get; set; } = [];
    public Dictionary<string, Photo[]> AlbumsById { get; set; } = [];
    public Task<Album[]> Albums(CancellationToken ct) => Task.FromResult(Array.Empty<Album>());
    public Task<Photo[]> AlbumPhotos(string id, CancellationToken ct) => Task.FromResult(AlbumsById.GetValueOrDefault(id) ?? []);
    public Task<Photo?> Photo(string id, CancellationToken ct, bool fresh = false) => Task.FromResult(Assets.GetValueOrDefault(id));
    public Task<Media> Preview(string id, CancellationToken ct) => throw new NotSupportedException();
}
