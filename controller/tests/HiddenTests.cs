using FamilyFrames;
using Microsoft.Extensions.Configuration;
using System.Text.Json;

int checks = 0;
void Check(bool condition, string message) { checks++; if (!condition) throw new Exception(message); }
void Reject(Action action, int status, string message) { try { action(); } catch (ApiException e) when (e.Status == status) { checks++; return; } throw new Exception(message); }
JsonElement Public(object value) => JsonSerializer.SerializeToElement(value, Security.Json);
const string collection = "00000000-0000-0000-0000-000000000001", otherCollection = "00000000-0000-0000-0000-000000000002";
const string a = "00000000-0000-0000-0000-000000000201", b = "00000000-0000-0000-0000-000000000202", c = "00000000-0000-0000-0000-000000000203";
var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
var frame = JsonSerializer.Deserialize<Frame>("{\"hiddenPhotos\":null}", Security.Json)!;
Check(frame.HiddenVersion == 0 && HiddenPolicy.Entries(frame, collection).Count == 0, "Legacy missing/null hidden metadata starts empty");
var hidden = HiddenPolicy.Set(frame, collection, a, true, now);
Check(hidden.HiddenVersion == 1 && hidden.ConfigVersion == frame.ConfigVersion + 1 && hidden.HiddenPhotos![a] == now, "Hide changes only private preference and versions");
Check(ReferenceEquals(HiddenPolicy.Set(hidden, collection, a, true, now.AddDays(1)), hidden), "Repeated desired hide is idempotent with stable ordering/version");
var removed = HiddenPolicy.Set(hidden, collection, a, false, now);
Check(removed.HiddenVersion == 2 && HiddenPolicy.Entries(removed, collection).Count == 0, "Unhide advances version once");
Check(ReferenceEquals(HiddenPolicy.Set(removed, collection, a, false, now), removed), "Repeated unhide is idempotent");
Check(HiddenPolicy.Entries(hidden, otherCollection).Count == 0, "Same asset ID in another source generation cannot inherit hiding");
var reset = HiddenPolicy.Reset(hidden, otherCollection);
Check(reset.HiddenVersion == 2 && reset.HiddenPhotos is null && reset.HiddenCollectionId == otherCollection, "Collection reset clears preferences and keeps version monotonic");
Check(!Public(hidden.Public()).EnumerateObject().Any(p => p.Name.StartsWith("hidden", StringComparison.OrdinalIgnoreCase)), "Private preferences not exposed in website frame DTO");
var roundtrip = JsonSerializer.Deserialize<Frame>(JsonSerializer.Serialize(hidden, Security.Json), Security.Json)!;
Check(roundtrip.HiddenPhotos![a] == now && roundtrip.HiddenCollectionId == collection && roundtrip.HiddenVersion == 1, "Hidden map/version/scope persist across serialization");

var full = frame with { HiddenCollectionId = collection, HiddenPhotos = Enumerable.Range(1, 1000).ToDictionary(i => new Guid(i, 0, 0, new byte[8]).ToString(), _ => now) };
Reject(() => HiddenPolicy.Set(full, collection, a, true, now), 422, "Bounded map must reject a new1001st entry");
Check(full.HiddenPhotos.Count == 1000, "Rejected capacity change does not mutate original map");
string first = full.HiddenPhotos.Keys.First();
var room = HiddenPolicy.Set(full, collection, first, false, now);
Check(HiddenPolicy.Set(room, collection, a, true, now).HiddenPhotos!.Count == 1000, "Restoring one photo makes room for another hide");
Reject(() => HiddenPolicy.Next(long.MaxValue), 409, "Hidden version cannot wrap");

var library = new HiddenLibrary();
var pa = new Photo(a, "Album", now, "Private caption A", now, Security.Hash("a"), false);
var pb = new Photo(b, "Album", now.AddDays(-1), "Private caption B", now.AddDays(-1), Security.Hash("b"), false);
var pc = new Photo(c, "Album", now.AddDays(-2), "Private caption C", now.AddDays(-2), Security.Hash("c"), false);
library.Assets = new() { [a] = pa, [b] = pb, [c] = pc };
library.AlbumsById = new() { ["album"] = [pa, pb, pc] };
frame = frame with { AlbumIds = ["album"], PhotoIds = [a], Settings = new() { MaxCachePhotos = 1 } };
var eligible = await CachePolicy.Eligible(frame, library, default);
frame = Enumerable.Range(0, 1000).Select(i => frame with { CacheSelectionSeed = "hidden-test-" + i }).First(candidate => eligible.Select(candidate, collection).Single().Id == a);
Check(eligible.Select(frame, collection).Single().Id == a, "Existing explicit-first retention unchanged");
hidden = HiddenPolicy.Set(frame, collection, a, true, now);
Check(eligible.Select(hidden, collection).Single().Id != a, "Hidden entry filtered BEFORE candidate cap so next eligible photo fills its place");
Check(eligible.Select(hidden with { Settings = hidden.Settings with { MaxCachePhotos = 3 } }, otherCollection).Any(p => p.Id == a), "Retention uses supplied source generation rather than stale hidden map");
Check(eligible.Select(frame with { Id = "other-frame", Settings = frame.Settings with { MaxCachePhotos = 3 } }, collection).Any(p => p.Id == a), "Another frame does not inherit hidden preferences");
var state = Public(HiddenPolicy.State(hidden, collection, eligible));
Check(state.GetProperty("entries")[0].GetProperty("available").GetBoolean(), "Hidden availability uses full assignment beyond visible candidate cap");
var page = Public(HiddenPolicy.Page(hidden, collection, eligible, 0, 6)); var item = page.GetProperty("items")[0];
Check(item.GetProperty("available").GetBoolean() && item.GetProperty("previewUrl").GetString()!.Contains("/hidden/" + a + "/preview?collectionId=" + collection + "&mediaRevision="), "Available hidden photo gets separate revision-bound preview URL");
Check(!item.TryGetProperty("description", out _), "Hidden gallery returns only needed album/date metadata");
Check(library.AlbumReads == 1 && library.PhotoReads == 1, "Visible list, hidden state and page reuse one assignment snapshot without per-item crawling");
var ordered = HiddenPolicy.Set(HiddenPolicy.Set(hidden, collection, c, true, now.AddMinutes(1)), collection, b, true, now.AddMinutes(1));
Check(HiddenPolicy.Ordered(ordered, collection).SequenceEqual([b, c, a]), "Newest hide first; ordinal ID breaks equal timestamp ties");
Check(Public(HiddenPolicy.Page(ordered, collection, eligible, 1, 1)).GetProperty("items")[0].GetProperty("id").GetString() == c, "Page offsets follow the same stable order");
Check(Public(HiddenPolicy.State(ordered, collection, eligible)).GetProperty("entries").EnumerateArray().Select(x => x.GetProperty("id").GetString()).SequenceEqual([b, c, a]), "Manifest hidden order exactly matches gallery pages");
Check(Public(HiddenPolicy.Page(ordered, collection, eligible, 1000, 12)).GetProperty("items").GetArrayLength() == 0, "End page is empty within bound");
foreach (var pair in new[] { (-1, 6), (1001, 6), (0, 0), (0, 13) }) Reject(() => HiddenPolicy.Page(hidden, collection, eligible, pair.Item1, pair.Item2), 400, "Invalid page range rejected");

library.Assets.Remove(a); library.AlbumsById["album"] = [pb, pc];
var revoked = await CachePolicy.Eligible(hidden, library, default);
item = Public(HiddenPolicy.Page(hidden, collection, revoked, 0, 6)).GetProperty("items")[0];
Check(item.EnumerateObject().Count() == 2 && item.GetProperty("id").GetString() == a && !item.GetProperty("available").GetBoolean(), "Revoked hidden entry exposes no old metadata or media URL");
Check(!Public(HiddenPolicy.State(hidden, collection, revoked)).GetProperty("entries")[0].GetProperty("available").GetBoolean(), "Same hidden version carries new revocation availability");
Check(HiddenPolicy.Set(hidden, collection, a, false, now).HiddenPhotos!.Count == 0, "Unavailable hidden preference can still be removed");
library.Assets[a] = pa; library.AlbumsById["album"] = [pa, pb, pc];
Check(!(await CachePolicy.Eligible(hidden, library, default)).Select(hidden, collection).Any(p => p.Id == a), "Temporary unassignment does not forget hiding when photo is shared again");
library.Fail = true;
try { await CachePolicy.Eligible(hidden, library, default); throw new Exception("Outage silently marked photos unavailable"); } catch (HttpRequestException) { checks++; }

string temporary = Path.Combine(Path.GetTempPath(), "family-frame-hidden-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new StateStore(temporary);
    store.Change(db => { db.Sources[0] = db.Sources[0] with { CollectionId = collection, DefaultKeyFingerprint = Security.Hash("old-key") }; db.Frames.Add(hidden); return true; });
    var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Frame:ImmichApiKey"] = "new-key" }).Build();
    using (var sources = new SourceLibraries(store, config, true))
    {
        var changed = store.Snapshot(); var stored = changed.Frames.Single();
        Check(stored.HiddenPhotos is null && stored.HiddenCollectionId == changed.Sources[0].CollectionId && stored.HiddenVersion > hidden.HiddenVersion, "Default key replacement clears old collection's private hiding state atomically");
    }
    Check(new StateStore(temporary).Snapshot().Frames[0].HiddenPhotos is null, "Collection reset survives a controller restart");
}
finally
{
    string target = Path.GetFullPath(temporary), parent = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
    if (Path.GetDirectoryName(target) != parent || !Path.GetFileName(target).StartsWith("family-frame-hidden-", StringComparison.Ordinal)) throw new Exception("Refused unexpected diagnostic cleanup path");
    Directory.Delete(target, true);
}
Console.WriteLine($"Passed {checks} hidden preference, scope, retention, availability, pagination and persistence assertions. No network/device calls.");

sealed class HiddenLibrary : IPhotoLibrary
{
    public bool Configured => true;
    public string Mode => "fixtures";
    public Dictionary<string, Photo> Assets = [];
    public Dictionary<string, Photo[]> AlbumsById = [];
    public int AlbumReads, PhotoReads;
    public bool Fail;
    public Task<Album[]> Albums(CancellationToken ct) => Task.FromResult(Array.Empty<Album>());
    public Task<Photo[]> AlbumPhotos(string id, CancellationToken ct) { AlbumReads++; if (Fail) throw new HttpRequestException("synthetic outage"); return Task.FromResult(AlbumsById.GetValueOrDefault(id) ?? []); }
    public Task<Photo?> Photo(string id, CancellationToken ct, bool fresh = false) { PhotoReads++; return Task.FromResult(Assets.GetValueOrDefault(id)); }
    public Task<Media> Preview(string id, CancellationToken ct) => throw new NotSupportedException();
}
