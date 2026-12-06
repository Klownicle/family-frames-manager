using System.Text.Json;
using FamilyFrames;
using Microsoft.Extensions.Configuration;
using System.Net;
using System.Text;

int checks = 0;
void Check(bool value, string description) { checks++; if (!value) throw new Exception(description); }
JsonElement List(int count) => JsonSerializer.SerializeToElement(Enumerable.Range(1, count).Select(number => $"00000000-0000-0000-0000-{number:000000000000}"));
void Reject(JsonElement input, int limit, string property, string expected)
{
    try { Security.Ids(input, limit, property); throw new Exception("Invalid assignment request was accepted"); }
    catch (ApiException failure) { Check(failure.Status == 400 && failure.Message == expected, "Assignment error must identify its actual field/bound without exposing IDs"); }
}

Check(Security.Ids(List(58), Frame.MaxAlbumAssignments, "albumIds").Length == 58, "The owner's 58-album selection is supported without truncation");
Check(Security.Ids(List(200), Frame.MaxAlbumAssignments, "albumIds").Length == 200, "200 albums is the supported boundary");
Reject(List(201), Frame.MaxAlbumAssignments, "albumIds", "Select at most 200 whole albums per frame; this request contains 201.");
Check(Security.Ids(List(1000), 1000, "photoIds").Length == 1000, "1000 direct choices remains supported");
Reject(List(1001), 1000, "photoIds", "Select at most 1000 direct photo choices per frame; this request contains 1001.");
foreach (var input in new[] { "null", "{}", "\"album\"", "1", "true" })
    foreach (string property in new[] { "albumIds", "photoIds" })
        Reject(JsonDocument.Parse(input).RootElement, property == "albumIds" ? Frame.MaxAlbumAssignments : Frame.MaxPhotoAssignments, property, property + " must be an array of identifiers.");
Check(Security.Ids(List(0), Frame.MaxAlbumAssignments, "albumIds").Length == 0, "Explicit empty selection clears assignments");
string id = "abcdef01-0000-0000-0000-000000000001";
Check(Security.Ids(JsonSerializer.SerializeToElement(new[] { id, id.ToUpperInvariant() }), Frame.MaxAlbumAssignments, "albumIds").SequenceEqual(new[] { id }), "ID normalization and deduplication are preserved");
Reject(JsonDocument.Parse("[null]").RootElement, Frame.MaxAlbumAssignments, "albumIds", "Invalid identifier.");
Reject(JsonDocument.Parse("[42]").RootElement, 1000, "photoIds", "Expected a string value.");
var handler = new AlbumHandler();
using var library = new ImmichLibrary(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Frame:ImmichUrl"] = "https://synthetic.invalid", ["Frame:ImmichApiKey"] = "synthetic-only" }).Build(), handler: handler);
string[] albumIds = Security.Ids(List(200), Frame.MaxAlbumAssignments, "albumIds");
var frame = new Frame { AlbumIds = albumIds, Settings = new() { MaxCachePhotos = 7 } };
var selected = await CachePolicy.Select(frame, library, CancellationToken.None);
Check(handler.Requests == 400 && selected.Length == 7, "200 scoped album reads produce only the independent configured photo count");
await CachePolicy.Select(frame, library, CancellationToken.None);
Check(handler.Requests == 400, "A full 200-album frame reuses its 25-second metadata cache rather than clearing it at 100");
Check((await CachePolicy.Eligible(frame, library, CancellationToken.None)).Find(albumIds[^1]) is not null, "The 200th album remains eligible even outside the retained photo cap");
Check(new FrameSettings().MaxCachePhotos == 500, "Raising album capacity does not increase the default photo cache count");
Console.WriteLine($"Passed {checks} assignment boundary/type/normalization assertions. No network/device calls.");

sealed class AlbumHandler : HttpMessageHandler
{
    public int Requests;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests++;
        object body;
        if (request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath.StartsWith("/api/albums/", StringComparison.Ordinal))
            body = new { id = request.RequestUri.Segments[^1], albumName = "Synthetic", assetCount = 1 };
        else if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/api/search/metadata")
        {
            using var query = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            string id = query.RootElement.GetProperty("albumIds")[0].GetString()!;
            if (query.RootElement.GetProperty("albumIds").GetArrayLength() != 1 || query.RootElement.GetProperty("type").GetString() != "IMAGE") throw new Exception("Unscoped album search");
            body = new { assets = new { items = new[] { new { id, type = "IMAGE", fileCreatedAt = "2026-01-01T00:00:00Z" } }, nextPage = (string?)null } };
        }
        else throw new Exception("Unexpected upstream request");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
    }
}
