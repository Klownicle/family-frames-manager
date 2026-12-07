using FamilyFrames;
using Microsoft.Extensions.Configuration;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

int checks = 0;
void Check(bool yes, string description) { checks++; if (!yes) throw new Exception(description); }
JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();
const string id = "00000000-0000-0000-0000-000000000201";
var metadata = JsonNode.Parse("""{"id":"00000000-0000-0000-0000-000000000201","type":"IMAGE","checksum":"AAAAAAAAAAAAAAAAAAAAAAAAAAA=","fileModifiedAt":"2026-01-01T00:00:00Z","updatedAt":"2026-01-02T00:00:00Z","thumbhash":"abc","width":1000,"height":800,"isEdited":false} """)!.AsObject();
string Version() => FocusPolicy.MediaRevision(Json(metadata.ToJsonString()))!;
string version = Version();
Check(FocusPolicy.ValidRevision(version), "Complete upstream metadata produces opaque lowercase revision");
Check(!version.Contains("AAAA"), "Raw checksum not returned");
metadata["person"] = "not used";
Check(Version() == version, "Unrelated identity metadata excluded from revision");
foreach (string field in new[] { "checksum", "updatedAt", "fileModifiedAt", "thumbhash", "width", "height", "isEdited" })
{
    var old = metadata[field]!.DeepClone();
    metadata[field] = field switch { "isEdited" => JsonValue.Create(true), "width" or "height" => JsonValue.Create(999), "updatedAt" or "fileModifiedAt" => JsonValue.Create("2026-02-01T00:00:00Z"), _ => JsonValue.Create("BBBBBBBBBBBBBBBBBBBBBBBBBBBB") };
    Check(Version() != version, "Revision changes with " + field); metadata[field] = old;
}
Check(FocusPolicy.MediaRevision(Json("{}")) == null && FocusPolicy.MediaRevision(Json("null")) == null, "Missing metadata cannot acquire a guessed revision");
metadata["width"] = null; Check(Version() is not null, "Nullable dimensions do not break ordinary photo mapping"); metadata["width"] = 1000;
Check(!FocusPolicy.ValidRevision(new string('A', 64)) && !FocusPolicy.ValidRevision("../x") && !FocusPolicy.ValidRevision(null), "Unsafe revision syntax rejected");

JsonObject Box(int x1 = 100, int y1 = 100, int x2 = 300, int y2 = 400) => new() { ["imageWidth"] = 1000, ["imageHeight"] = 800, ["boundingBoxX1"] = x1, ["boundingBoxY1"] = y1, ["boundingBoxX2"] = x2, ["boundingBoxY2"] = y2, ["id"] = "private-face-id", ["person"] = new JsonObject { ["id"] = "private-person-id", ["name"] = "PRIVATE NAME" } };
var boxes = new JsonArray(Box(), Box(600, 200, 900, 700));
FocusRegion? Region(JsonNode value) => FocusPolicy.Parse(Json(value.ToJsonString()));
var union = Region(boxes)!;
Check(union == new FocusRegion(.1, .125, .9, .875, 1.25), "Union includes both faces without identifying fields");
var output = JsonSerializer.Serialize(union, Security.Json);
Check(!output.Contains("private") && !output.Contains("person") && !output.Contains("name"), "No upstream identity data serializes in region");
Check(Region(new JsonArray(Box(-20, -10, 500, 900))) == new FocusRegion(0, 0, .5, 1, 1.25), "Intersect partly out-of-image geometry");
Check(Region(new JsonArray(Box(-500, 0, -100, 100))) == null, "Entirely outside-image geometry has no focus");
Check(Region(new JsonArray()) == null && FocusPolicy.Parse(Json("{}")) == null, "Empty or unsupported response is optional");
foreach (string field in new[] { "imageWidth", "imageHeight", "boundingBoxX1", "boundingBoxY1", "boundingBoxX2", "boundingBoxY2" })
{
    var malformed = Box(); malformed[field] = "10";
    Check(Region(new JsonArray(Box(), malformed)) == null, "Malformed group member rejects entire group: " + field);
}
var inconsistent = Box(); inconsistent["imageWidth"] = 900;
Check(Region(new JsonArray(Box(), inconsistent)) == null, "Mixed coordinate spaces reject whole group");
Check(Region(new JsonArray(Box(300, 100, 100, 400))) == null, "Inverted rectangle rejected");
var excessive = new JsonArray(); for (int i = 0; i < 129; i++) excessive.Add(Box());
Check(Region(excessive) == null, "Never truncate an oversized face group");
var fractional = Box(); fractional["boundingBoxX1"] = 1.5;
Check(Region(new JsonArray(fractional)) == null, "Fractional unexpected upstream coordinate rejected");

var cache = new FocusCache(2, 2); var now = DateTimeOffset.UtcNow;
var a = new FocusKey("a", "generation1", id, version); var b = a with { SourceId = "b" }; var c = a with { CollectionId = "generation2" };
Check(cache.Reserve(a, now, out var absent) && absent is null, "Miss reserves one work item");
Check(!cache.Reserve(a, now, out _), "Concurrent duplicate cannot reserve a second item");
Check(cache.Reserve(b, now, out _) && !cache.Reserve(c, now, out _), "Pending work bounded and isolated by account");
cache.Complete(a, union, now.AddMinutes(60)); cache.Complete(b, null, now.AddMinutes(10));
Check(!cache.Reserve(a, now, out var found) && found == union, "Completed positive hint reused");
Check(!cache.Reserve(b, now, out var negative) && negative is null, "Negative results suppress repeated requests");
Check(cache.Reserve(c, now, out _) && cache.Counts.Pending == 1, "Collection rotation cannot reuse prior hints");
cache.Complete(c, union, now.AddMinutes(30)); Check(cache.Counts.Cached == 2, "Cache never exceeds entry bound");
Check(cache.Reserve(a, now.AddHours(2), out _), "Expiry refreshes instead of serving stale geometry");
cache.Abandon(a); Check(cache.Reserve(a, now.AddHours(2), out _), "Canceled work releases reservation"); cache.Abandon(a);
var concurrent = new FocusCache(10, 10); int reserved = 0;
Parallel.For(0, 100, _ => { if (concurrent.Reserve(a, now, out var ignored)) Interlocked.Increment(ref reserved); });
Check(reserved == 1 && concurrent.Counts.Pending == 1, "Actual concurrent reservations deduplicate");

var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Frame:ImmichUrl"] = "https://immich.invalid", ["Frame:ImmichApiKey"] = "fixture-secret-key-123456789", ["Frame:ImmichHeaders:x-test"] = "fixture-proxy-value" }).Build();
var handler = new MockHandler(metadata, boxes);
using var library = new ImmichLibrary(config, handler: handler);
var photo = (await library.Photo(id, default))!;
Check(photo.AlbumName=="Christmas - 2024","Individually selected photos retain their actual album membership");
Check(photo.MediaRevision == version && photo.IsEdited == false, "Asset mapping binds metadata version without names");
Check(await library.Focus(photo, default) == union, "Adapter reads anonymous focus under same source credentials");
Check(handler.Calls.All(path => path == "/api/assets/" + id || path == "/api/faces?id=" + id || path == "/api/albums?assetId=" + id), "No people/edit endpoints or modifying requests");
Check(handler.Calls.Count(path => path.Contains("faces")) == 1, "One face request for enrichment");
handler.Mode = "edit-during-faces"; Check(await library.Focus(photo, default) == null, "Edit appearing during face read discards hint");
handler.Reset(); handler.Mode = "revert-during-faces"; Check(await library.Focus(photo, default) == null, "Same-shape edit/revert revision race discards hint");
handler.Reset(); handler.Mode = "forbidden";
try { await library.Focus(photo, default); throw new Exception("Face permission denial not distinguished"); } catch (FacePermissionException) { checks++; }
Check((await library.Preview(id, default, version)).Bytes.Length == 8, "Denied face access does not stop photo delivery");
handler.Reset(); handler.Mode = "redirect-faces";
try { await library.Focus(photo, default); throw new Exception("Redirect accepted"); } catch (ApiException e) when (e.Status == 502) { checks++; }
Check(!handler.Calls.Any(path => path.Contains("credential-sink")), "Redirect cannot carry upstream credentials elsewhere");
handler.Reset(); handler.Mode = "oversized-faces";
try { await library.Focus(photo, default); throw new Exception("Oversized response accepted"); } catch (ApiException e) when (e.Status is 413 or 502) { checks++; }
handler.Reset(); handler.Mode = "mutate-during-preview";
try { await library.Preview(id, default, version); throw new Exception("Changed preview accepted"); } catch (ApiException e) when (e.Status == 409) { checks++; }
handler.Reset();
try { await library.Preview(id, default, new string('a', 64)); throw new Exception("Old revision accepted"); } catch (ApiException e) when (e.Status == 409) { checks++; }
Check((await library.Preview(id, default)).Bytes.Length == 8, "Legacy callers without media revision remain supported");
int callsBeforeEdited = handler.Calls.Count;
Check(await library.Focus(photo with { IsEdited = true }, default) == null && handler.Calls.Count == callsBeforeEdited, "Known edited photos skip optional upstream work");
Check(await library.Focus(photo with { IsEdited = null }, default) == null && handler.Calls.Count == callsBeforeEdited, "Unknown edit state does not infer unedited");
var albumPhoto = (await library.AlbumPhotos("00000000-0000-0000-0000-000000000101", default)).Single();
Check(albumPhoto.MediaRevision == photo.MediaRevision, "Scoped search and asset detail have identical revision mapping");

// Exercise the actual two hosted workers with an in-memory library. No sockets.
string temporary = Path.Combine(Path.GetTempPath(), "family-frame-focus-" + Guid.NewGuid().ToString("N"));
try
{
    var state = new StateStore(temporary); var fake = new WorkerLibrary();
    using var sourceLibraries = new SourceLibraries(state, config, false, _ => fake);
    var frame = new Frame(); state.Change(db => { db.Frames.Add(frame); return true; });
    var source = state.Snapshot().Sources.Single();
    using var service = new FaceFocusService(state, sourceLibraries);
    for (int i = 0; i < 251; i++) service.GetOrQueue(frame, source, photo with { Id = Guid.NewGuid().ToString() });
    await service.StartAsync(default);
    for (int i = 0; i < 100 && fake.Active < 2; i++) await Task.Delay(10);
    Check(fake.Active == 2 && fake.Maximum == 2, "Hosted enrichment runs exactly two workers, never one request per photo in parallel");
    fake.Release.TrySetResult();
    for (int i = 0; i < 100 && fake.Calls < 4; i++) await Task.Delay(10);
    Check(fake.Calls >= 4 && fake.Maximum == 2, "Bounded queue progresses after work completes");
    await service.StopAsync(default);
    // A denied source gets at most the two already in flight, then a source cooldown.
    fake = new WorkerLibrary { Forbidden = true }; fake.Release.TrySetResult();
    using var deniedSources = new SourceLibraries(state, config, false, _ => fake);
    using var deniedService = new FaceFocusService(state, deniedSources);
    for (int i = 0; i < 251; i++) deniedService.GetOrQueue(frame, source, photo with { Id = Guid.NewGuid().ToString() });
    await deniedService.StartAsync(default); await Task.Delay(400);
    int denialCalls = fake.Calls;
    for (int i = 0; i < 251; i++) deniedService.GetOrQueue(frame, source, photo with { Id = Guid.NewGuid().ToString() });
    await Task.Delay(150);
    Check(denialCalls is >= 1 and <= 2 && fake.Calls == denialCalls, "403 cooldown prevents a 251-photo permission storm, including repeated manifests");
    await deniedService.StopAsync(default);
    fake = new WorkerLibrary(); fake.Release.TrySetResult();
    using var changedSources = new SourceLibraries(state, config, false, _ => fake);
    using var changedService = new FaceFocusService(state, changedSources);
    changedService.GetOrQueue(frame, source, photo);
    frame = state.Update(frame.Id, old => old with { ConfigVersion = old.ConfigVersion + 1 });
    await changedService.StartAsync(default); await Task.Delay(100);
    Check(fake.Calls == 0, "Changed frame configuration invalidates queued work before upstream read");
    changedService.GetOrQueue(frame, source, photo);
    for (int i = 0; i < 100 && fake.Calls == 0; i++) await Task.Delay(10);
    Check(fake.Calls == 1, "Invalidated work abandons reservation and can be queued by fresh manifest");
    await changedService.StopAsync(default);
    using var adapterSources = new SourceLibraries(state, config, false, _ => new ImmichLibrary(config, handler: new MockHandler(metadata, boxes)));
    using var adapterService = new FaceFocusService(state, adapterSources);
    await adapterService.StartAsync(default);
    FocusRegion? actual = null;
    for (int i = 0; i < 100 && actual is null; i++) { actual = adapterService.GetOrQueue(frame, source, photo); await Task.Delay(10); }
    Check(actual == union, "Hosted service and actual adapter enrich together without a socket");
    await adapterService.StopAsync(default);
}
finally
{
    string target = Path.GetFullPath(temporary), parent = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
    if (Path.GetDirectoryName(target) != parent || !Path.GetFileName(target).StartsWith("family-frame-focus-", StringComparison.Ordinal)) throw new Exception("Refused unexpected diagnostic cleanup path");
    Directory.Delete(target, true);
}
Console.WriteLine($"Passed {checks} face geometry, revision binding, bounded cache and mock-HTTP assertions. No network/device calls.");

sealed class MockHandler(JsonObject original, JsonArray faces) : HttpMessageHandler
{
    public string Mode = "";
    public readonly List<string> Calls = [];
    private JsonObject asset = (JsonObject)original.DeepClone();
    public void Reset() { Mode = ""; asset = (JsonObject)original.DeepClone(); }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if ((request.Method != HttpMethod.Get && request.RequestUri!.AbsolutePath != "/api/search/metadata") || request.RequestUri!.Host != "immich.invalid" || request.Headers.GetValues("x-api-key").Single() != "fixture-secret-key-123456789" || request.Headers.GetValues("x-test").Single() != "fixture-proxy-value" || request.Headers.Contains("Authorization")) throw new Exception("HTTP credential/origin/method boundary failed");
        string path = request.RequestUri.PathAndQuery; Calls.Add(path);
        HttpResponseMessage JsonResponse(JsonNode data) => new(HttpStatusCode.OK) { Content = new StringContent(data.ToJsonString(), Encoding.UTF8, "application/json") };
        if (path.StartsWith("/api/albums?assetId=")) return Task.FromResult(JsonResponse(new JsonArray(new JsonObject { ["id"]="00000000-0000-0000-0000-000000000101", ["albumName"]="Christmas - 2024" })));
        if (path.StartsWith("/api/albums/")) return Task.FromResult(JsonResponse(new JsonObject { ["albumName"] = "Test" }));
        if (path == "/api/search/metadata") return Task.FromResult(JsonResponse(new JsonObject { ["assets"] = new JsonObject { ["items"] = new JsonArray(asset.DeepClone()), ["nextPage"] = null } }));
        if (path.Contains("/thumbnail?"))
        {
            if (Mode == "mutate-during-preview") asset["updatedAt"] = "2026-03-01T00:00:00Z";
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[8]) };
            response.Content.Headers.ContentType = new("image/png"); return Task.FromResult(response);
        }
        if (path.StartsWith("/api/faces?"))
        {
            if (Mode == "forbidden") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            if (Mode == "redirect-faces") { var redirect = new HttpResponseMessage(HttpStatusCode.Redirect); redirect.Headers.Location = new("https://credential-sink.invalid"); return Task.FromResult(redirect); }
            if (Mode == "oversized-faces") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[1024 * 1024 + 1]) });
            if (Mode == "edit-during-faces") asset["isEdited"] = true;
            if (Mode is "edit-during-faces" or "revert-during-faces") asset["updatedAt"] = "2026-02-01T00:00:00Z";
            return Task.FromResult(JsonResponse(faces));
        }
        return Task.FromResult(JsonResponse(asset));
    }
}

sealed class WorkerLibrary : IPhotoLibrary
{
    public bool Configured => true;
    public string Mode => "fixtures";
    public TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Active, Maximum, Calls;
    public bool Forbidden;
    public Task<Album[]> Albums(CancellationToken ct) => Task.FromResult(Array.Empty<Album>());
    public Task<Photo[]> AlbumPhotos(string id, CancellationToken ct) => throw new NotSupportedException();
    public Task<Photo?> Photo(string id, CancellationToken ct, bool fresh = false) => throw new NotSupportedException();
    public Task<Media> Preview(string id, CancellationToken ct) => throw new NotSupportedException();
    public async Task<FocusRegion?> Focus(Photo photo, CancellationToken ct)
    {
        Interlocked.Increment(ref Calls); int active = Interlocked.Increment(ref Active);
        int old; do { old = Maximum; } while (active > old && Interlocked.CompareExchange(ref Maximum, active, old) != old);
        try { await Release.Task.WaitAsync(ct); if (Forbidden) throw new FacePermissionException(); return new(.1, .1, .8, .8, 1.25); }
        finally { Interlocked.Decrement(ref Active); }
    }
}
