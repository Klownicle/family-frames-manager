using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

namespace FamilyFrames;

public interface IPhotoLibrary
{
    bool Configured { get; }
    string Mode { get; }
    Task<Album[]> Albums(CancellationToken ct);
    Task<Photo[]> AlbumPhotos(string id, CancellationToken ct);
    Task<Photo?> Photo(string id, CancellationToken ct, bool fresh = false);
    Task<Media> Preview(string id, CancellationToken ct);
    Task<Photo[]> ManagedPhotos(CancellationToken ct) => Task.FromResult(Array.Empty<Photo>());
    async Task<HashSet<string>> ManagedAssetIds(string sourceId, CancellationToken ct) =>
        (await ManagedPhotos(ct)).Select(photo => photo.Id).ToHashSet(StringComparer.Ordinal);
    Task<FocusRegion?> Focus(Photo photo, CancellationToken ct) => Task.FromResult<FocusRegion?>(null);
    async Task<Media> Preview(string id, CancellationToken ct, string? mediaRevision)
    {
        if (mediaRevision is null) return await Preview(id, ct);
        FocusPolicy.RequireRevision(await Photo(id, ct, true), mediaRevision);
        var media = await Preview(id, ct);
        FocusPolicy.RequireRevision(await Photo(id, ct, true), mediaRevision);
        return media;
    }
}

public sealed class ImmichLibrary : IPhotoLibrary, IDisposable
{
    private readonly HttpClient client;
    private readonly Uri? endpoint;
    private readonly string key;
    private readonly Dictionary<string, string> headers;
    private readonly ConcurrentDictionary<string, (DateTimeOffset Until, Photo[] Photos)> albums = new();
    private readonly object albumCacheGate = new();
    private readonly ConcurrentDictionary<string,(DateTimeOffset Until,string? Name)> membershipNames=new();
    private readonly ConcurrentDictionary<string, (DateTimeOffset Until, Photo? Photo)> photos = new();
    public bool Configured => endpoint is not null && key.Length > 0;
    public string Mode => "immich";

    public ImmichLibrary(IConfiguration config, string? apiKey = null, HttpMessageHandler? handler = null)
    {
        key = apiKey ?? config["Frame:ImmichApiKey"] ?? "";
        headers = config.GetSection("Frame:ImmichHeaders").Get<Dictionary<string, string>>() ?? [];
        foreach (var h in headers)
            if (!h.Key.StartsWith("x-", StringComparison.OrdinalIgnoreCase) && !h.Key.StartsWith("CF-Access-", StringComparison.OrdinalIgnoreCase) || h.Key.Equals("x-api-key", StringComparison.OrdinalIgnoreCase) || h.Value.Any(c => c is '\r' or '\n') || h.Key.Length > 100 || h.Value.Length > 4096)
                throw new InvalidOperationException("Immich proxy headers must be safe x-* or CF-Access-* headers, excluding x-api-key.");
        var url = config["Frame:ImmichUrl"];
        if (!string.IsNullOrWhiteSpace(url))
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "") throw new InvalidOperationException("Invalid Immich endpoint.");
            if (uri.Scheme == "http" && !config.GetValue<bool>("Frame:AllowImmichHttp")) throw new InvalidOperationException("Internal HTTP to Immich needs Frame:AllowImmichHttp=true.");
            endpoint = new Uri(uri.AbsoluteUri.TrimEnd('/') + (uri.AbsolutePath.TrimEnd('/').EndsWith("/api", StringComparison.Ordinal) ? "/" : "/api/"));
        }
        client = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate, MaxConnectionsPerServer = 8, ConnectTimeout = TimeSpan.FromSeconds(10) }) { Timeout = TimeSpan.FromSeconds(25) };
    }

    public async Task<Album[]> Albums(CancellationToken ct)
    {
        using var doc = await Json("albums", ct);
        return doc!.RootElement.EnumerateArray().Select(a => new Album(Security.Id(a.GetProperty("id").GetString()), Text(a, "albumName") ?? "Album", a.TryGetProperty("assetCount", out var count) ? count.GetInt32() : 0, Text(a, "albumThumbnailAssetId"))).ToArray();
    }
    public async Task<Photo[]> AlbumPhotos(string id, CancellationToken ct)
    {
        id = Security.Id(id);
        if (albums.TryGetValue(id, out var cached) && cached.Until > DateTimeOffset.UtcNow) return cached.Photos;
        using var doc = await Json("albums/" + id, ct, true);
        if (doc is null) return [];
        var root = doc.RootElement;
        // v3.3 no longer embeds assets in album details. Search is a read-only POST,
        // confined to this access-checked album on every page (never an unscoped library search).
        var selected = new Dictionary<string, Photo>();
        for (int page = 1; ; page++)
        {
            if (page > 25) throw new ApiException(502, "Album exceeds the pilot limit of 25,000 photos.");
            using var search = await Json("search/metadata", ct, body: new { albumIds = new[] { id }, type = "IMAGE", size = 1000, page, withExif = true, withDeleted = false, isOffline = false, order = "desc" });
            if (!search!.RootElement.TryGetProperty("assets", out var assets) || !assets.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array || !assets.TryGetProperty("nextPage", out var nextPage)) throw new ApiException(502, "Immich search response has an unsupported shape.");
            foreach (var asset in items.EnumerateArray())
            {
                var photo = Map(asset, Text(root, "albumName"));
                if (photo is not null) selected.TryAdd(photo.Id, photo);
            }
            if (nextPage.ValueKind == JsonValueKind.Null) break;
            if (nextPage.ValueKind != JsonValueKind.String || !int.TryParse(nextPage.GetString(), out int next) || next != page + 1) throw new ApiException(502, "Immich search returned an invalid next page.");
        }
        var result = selected.Values.ToArray();
        lock (albumCacheGate)
        {
            // One full 200-album frame must fit without clearing its own cache.
            // Evict one oldest entry at capacity; network reads never hold this lock.
            if (!albums.ContainsKey(id) && albums.Count >= 256)
            {
                string oldest = albums.MinBy(pair => pair.Value.Until).Key;
                albums.TryRemove(oldest, out _);
            }
            albums[id] = (DateTimeOffset.UtcNow.AddSeconds(25), result);
        }
        return result;
    }
    // Managed upload originals on this installation are separate from read-only external archives.
    // Query via the source user's API; never read the host filesystem or accept arbitrary client paths.
    public async Task<Photo[]> ManagedPhotos(CancellationToken ct)
    {
        const string cacheKey="managed-uploads";
        if(albums.TryGetValue(cacheKey,out var cached)&&cached.Until>DateTimeOffset.UtcNow)return cached.Photos;
        var selected=new Dictionary<string,Photo>();string? cursor=null;var seen=new HashSet<string>();
        for(int page=0;;page++)
        {
            if(page>=100)throw new ApiException(502,"Managed uploads exceed the100,000 photo enumeration budget.");
            var filter=new {type=new {eq="IMAGE"},isOffline=new {eq=false},visibility=new {notIn=new[]{"hidden","locked"}},or=new[]{new {originalPath=new {startsWith="/data/library/"}},new {originalPath=new {startsWith="/data/upload/"}}}};
            var body=new Dictionary<string,object>{{"filter",filter},{"size",1000},{"withExif",true}};if(cursor is not null)body["cursor"]=cursor;
            using var doc=await Json("search/metadata",ct,body:body);
            if(!doc!.RootElement.TryGetProperty("assets",out var assets)||!assets.TryGetProperty("items",out var items)||items.ValueKind!=JsonValueKind.Array||!assets.TryGetProperty("nextCursor",out var next))throw new ApiException(502,"Immich managed-upload search response is unsupported.");
            foreach(var item in items.EnumerateArray()){var photo=Map(item,"Camera uploads");if(photo is not null)selected.TryAdd(photo.Id,photo);}
            if(next.ValueKind==JsonValueKind.Null)break;
            if(next.ValueKind!=JsonValueKind.String||string.IsNullOrEmpty(cursor=next.GetString())||cursor.Length>4096||!seen.Add(cursor))throw new ApiException(502,"Immich returned an invalid managed-upload cursor.");
        }
        var result=selected.Values.ToArray();albums[cacheKey]=(DateTimeOffset.UtcNow.AddSeconds(25),result);return result;
    }
    public async Task<Photo?> Photo(string id, CancellationToken ct, bool fresh = false)
    {
        id = Security.Id(id);
        if (!fresh && photos.TryGetValue(id, out var cached) && cached.Until > DateTimeOffset.UtcNow) return cached.Photo;
        using var doc = await Json("assets/" + id, ct, true);
        var result = doc is null ? null : Map(doc.RootElement, null);
        if(result is not null)
        {
            if(!membershipNames.TryGetValue(id,out var membership)||membership.Until<=DateTimeOffset.UtcNow)
            {
                try
                {
                    using var listed=await Json("albums?assetId="+id,ct);
                    string? name=listed!.RootElement.ValueKind==JsonValueKind.Array?listed.RootElement.EnumerateArray().Select(a=>Text(a,"albumName")).Where(n=>!string.IsNullOrWhiteSpace(n)).Order(StringComparer.Ordinal).FirstOrDefault():null;
                    membership=(DateTimeOffset.UtcNow.AddMinutes(5),name is null?null:name[..Math.Min(200,name.Length)]);
                }
                catch(Exception failure)when(failure is ApiException or HttpRequestException || failure is TaskCanceledException && !ct.IsCancellationRequested)
                {
                    // Optional labels never prevent delivery. Retry failed lookups after a short backoff.
                    membership=(DateTimeOffset.UtcNow.AddSeconds(25),null);
                }
                if(membershipNames.Count>=5000)membershipNames.TryRemove(membershipNames.MinBy(p=>p.Value.Until).Key,out _);membershipNames[id]=membership;
            }
            if(membership.Name is not null)result=result with {AlbumName=membership.Name};
        }
        if (photos.Count > 5000) photos.Clear();
        photos[id] = (DateTimeOffset.UtcNow.AddSeconds(25), result);
        return result;
    }
    public async Task<Media> Preview(string id, CancellationToken ct)
        => await Preview(id, ct, null);
    public async Task<Media> Preview(string id, CancellationToken ct, string? mediaRevision)
    {
        id = Security.Id(id);
        var before = await Photo(id, ct, true);
        if (before is null) throw new ApiException(404, "Photo is not available.");
        if (mediaRevision is not null) FocusPolicy.RequireRevision(before, mediaRevision);
        using var response = await Request("assets/" + id + "/thumbnail?size=preview", ct);
        var type = response.Content.Headers.ContentType?.MediaType;
        if (type is not ("image/jpeg" or "image/png" or "image/webp")) throw new ApiException(502, "Immich returned an unsupported preview format.");
        var bytes = await ReadBounded(response.Content, 16 * 1024 * 1024, ct);
        if (mediaRevision is not null) FocusPolicy.RequireRevision(await Photo(id, ct, true), mediaRevision);
        return new(bytes, type);
    }
    public async Task<FocusRegion?> Focus(Photo photo, CancellationToken ct)
    {
        if (!FocusPolicy.ValidRevision(photo.MediaRevision) || photo.IsEdited != false) return null;
        var before = await Photo(photo.Id, ct, true);
        if (before is null || before.MediaRevision != photo.MediaRevision || before.IsEdited != false) return null;
        // v3.3.6 edit-table triggers set isEdited and asset.updatedAt in the edit
        // transaction. Faces are transformed to edited coordinates, while our
        // preview remains unedited: require the same unedited version on both sides.
        using var response = await Request("faces?id=" + Security.Id(photo.Id), ct, true);
        if (response.StatusCode == HttpStatusCode.Forbidden) throw new FacePermissionException();
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        using var doc = JsonDocument.Parse(await ReadBounded(response.Content, 1024 * 1024, ct), new JsonDocumentOptions { MaxDepth = 16 });
        var region = FocusPolicy.Parse(doc.RootElement);
        var after = await Photo(photo.Id, ct, true);
        return after is not null && after.MediaRevision == photo.MediaRevision && after.IsEdited == false ? region : null;
    }
    private async Task<JsonDocument?> Json(string relative, CancellationToken ct, bool missingAllowed = false, object? body = null)
    {
        using var response = await Request(relative, ct, missingAllowed, body);
        if (missingAllowed && response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden) return null;
        try { return JsonDocument.Parse(await ReadBounded(response.Content, 32 * 1024 * 1024, ct)); }
        catch (JsonException) { throw new ApiException(502, "Immich returned invalid metadata."); }
    }
    private async Task<HttpResponseMessage> Request(string relative, CancellationToken ct, bool missingAllowed = false, object? body = null)
    {
        if (!Configured) throw new ApiException(503, "Immich integration has not been configured.");
        // Never follow redirects: preview redirects can target full originals; all credentials remain on the configured origin.
        using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, new Uri(endpoint!, relative));
        if (body is not null) request.Content = JsonContent.Create(body);
        request.Headers.Add("x-api-key", key);
        request.Headers.Accept.ParseAdd("image/jpeg,image/png,image/webp,application/json");
        foreach (var header in headers) request.Headers.Add(header.Key, header.Value);
        var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode && !(missingAllowed && response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden))
        {
            response.Dispose();
            throw new ApiException(502, "Immich could not complete the request. Check server configuration and API permissions.");
        }
        return response;
    }
    public static async Task<byte[]> ReadBounded(HttpContent content, int limit, CancellationToken ct)
    {
        if (content.Headers.ContentLength > limit) throw new ApiException(502, "Upstream response exceeds the configured size limit.");
        await using var stream = await content.ReadAsStreamAsync(ct);
        return await ReadBounded(stream, limit, ct);
    }
    public static async Task<byte[]> ReadBounded(Stream stream, int limit, CancellationToken ct)
    {
        using var output = new MemoryStream();
        byte[] buffer = new byte[65536];
        int count;
        while ((count = await stream.ReadAsync(buffer, ct)) > 0)
        {
            if (output.Length + count > limit) throw new ApiException(413, "Payload exceeds the configured size limit.");
            output.Write(buffer, 0, count);
        }
        return output.ToArray();
    }
    private static string? Text(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static Photo? Map(JsonElement asset, string? albumName)
    {
        if (Text(asset, "type") != "IMAGE" || IsTrue(asset, "isTrashed") || IsTrue(asset, "isOffline") || Text(asset, "visibility") is "hidden" or "locked") return null;
        string? description = asset.TryGetProperty("exifInfo", out var exif) && exif.ValueKind == JsonValueKind.Object ? Text(exif, "description") : null;
        DateTimeOffset? taken = DateTimeOffset.TryParse(Text(asset, "localDateTime") ?? Text(asset, "fileCreatedAt"), out var date) ? date : null;
        DateTimeOffset? added = DateTimeOffset.TryParse(Text(asset, "createdAt"), out var uploaded) ? uploaded : null;
        // localDateTime may be a day-only value. Preserve the file instant for same-upload ties.
        DateTimeOffset? capture = DateTimeOffset.TryParse(Text(asset, "fileCreatedAt"), out var instant) ? instant : taken;
        bool? edited = asset.TryGetProperty("isEdited", out var editValue) && editValue.ValueKind is JsonValueKind.True or JsonValueKind.False ? editValue.GetBoolean() : null;
        return new(Security.Id(Text(asset, "id")), albumName, taken, description is null ? null : description[..Math.Min(description.Length, 500)], added, FocusPolicy.MediaRevision(asset), edited, CaptureInstant: capture);
    }
    private static bool IsTrue(JsonElement e, string key) => e.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;
    public void Dispose() => client.Dispose();
}

public sealed class FixtureLibrary : IPhotoLibrary
{
    public const string AlbumOne = "00000000-0000-0000-0000-000000000101";
    public const string AlbumTwo = "00000000-0000-0000-0000-000000000102";
    public const string PhotoOne = "00000000-0000-0000-0000-000000000201";
    public const string PhotoTwo = "00000000-0000-0000-0000-000000000202";
    public const string Video = "00000000-0000-0000-0000-000000000299";
    public bool Configured => true;
    public string Mode => "fixtures";
    public Task<Album[]> Albums(CancellationToken ct) => Task.FromResult(new[] { new Album(AlbumOne, "Demo · Warm colors", 1, PhotoOne), new Album(AlbumTwo, "Demo · Cool colors", 1, PhotoTwo) });
    public Task<Photo[]> AlbumPhotos(string id, CancellationToken ct) => Task.FromResult(id switch { AlbumOne => new[] { Make(PhotoOne) }, AlbumTwo => new[] { Make(PhotoTwo) }, _ => Array.Empty<Photo>() });
    public Task<Photo?> Photo(string id, CancellationToken ct, bool fresh = false) => Task.FromResult(id is PhotoOne or PhotoTwo ? Make(id) : null);
    public Task<Media> Preview(string id, CancellationToken ct)
    {
        if (id is not (PhotoOne or PhotoTwo)) throw new ApiException(404, "Photo not found.");
        return Task.FromResult(new Media(Png(id == PhotoOne), "image/png"));
    }
    public Task<FocusRegion?> Focus(Photo photo, CancellationToken ct) => Task.FromResult<FocusRegion?>(photo.Id == PhotoOne ? new(.25, .15, .75, .6, 1.6) : null);
    private static Photo Make(string id)
    {
        var date = new DateTimeOffset(2026, 1, id == PhotoOne ? 1 : 2, 12, 0, 0, TimeSpan.Zero);
        return new(id, id == PhotoOne ? "Demo · Warm colors" : "Demo · Cool colors", date, "Synthetic test image — no private photos", date, Security.Hash("fixture-preview-v1:" + id), false);
    }
    private static byte[] Png(bool warm)
    {
        const int width = 640, height = 400;
        using var png = new MemoryStream();
        png.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        byte[] ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8; ihdr[9] = 2;
        Chunk(png, "IHDR", ihdr);
        using var compressed = new MemoryStream();
        using (var zip = new ZLibStream(compressed, CompressionLevel.Fastest, true))
            for (int y = 0; y < height; y++)
            {
                zip.WriteByte(0);
                for (int x = 0; x < width; x++)
                {
                    zip.WriteByte((byte)(warm ? 150 + x * 100 / width : 20 + y * 60 / height));
                    zip.WriteByte((byte)(80 + y * 100 / height));
                    zip.WriteByte((byte)(warm ? 40 + y * 50 / height : 150 + x * 100 / width));
                }
            }
        Chunk(png, "IDAT", compressed.ToArray()); Chunk(png, "IEND", []);
        return png.ToArray();
    }
    private static void Chunk(Stream output, string type, byte[] data)
    {
        byte[] length = new byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, data.Length); output.Write(length);
        byte[] tag = Encoding.ASCII.GetBytes(type); output.Write(tag); output.Write(data);
        uint crc = 0xffffffff;
        foreach (byte b in tag.Concat(data)) { crc ^= b; for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0u); }
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(length, ~crc); output.Write(length);
    }
}
