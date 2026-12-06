using FamilyFrames;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 64 * 1024 * 1024);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow);
string edgeHeader = builder.Configuration["Frame:DeviceProxyHeaderName"] ?? "";
string edgeSecret = builder.Configuration["Frame:DeviceProxyHeaderValue"] ?? "";
if ((edgeHeader.Length == 0) != (edgeSecret.Length == 0) || (edgeHeader.Length > 0 &&
    (!System.Text.RegularExpressions.Regex.IsMatch(edgeHeader, "^(?:[xX]-|[cC][fF]-[aA][cC][cC][eE][sS][sS]-)[A-Za-z0-9-]{1,90}$") || edgeSecret.Length is < 16 or > 4096 || edgeSecret.Any(c => c is '\r' or '\n'))))
    throw new InvalidOperationException("Configure both a safe custom device proxy header name and its secret (16–4096 characters), or neither.");
string edgeHash = Security.Hash(edgeSecret);
var store = new StateStore(builder.Configuration["Frame:DataDirectory"] ?? Path.Combine(builder.Environment.ContentRootPath, "data"));
var administrator = new AdministratorAccess(store, builder.Configuration["Frame:AdminToken"] ?? "");
bool fixtures = string.Equals(builder.Configuration["Frame:Mode"], "Fixtures", StringComparison.OrdinalIgnoreCase);
if (fixtures && !builder.Environment.IsDevelopment()) throw new InvalidOperationException("Fixture mode requires the explicit Development environment.");
var sources = new SourceLibraries(store, builder.Configuration, fixtures);
builder.Services.AddSingleton(store);
builder.Services.AddSingleton(sources);
builder.Services.AddSingleton<FaceFocusService>();
builder.Services.AddHostedService(services => services.GetRequiredService<FaceFocusService>());
var limiter = new EnrollmentLimiter();
var app = builder.Build();
var focusService = app.Services.GetRequiredService<FaceFocusService>();

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Content-Security-Policy"] = "default-src 'self'; img-src 'self' blob: data:; style-src 'self' 'unsafe-inline'; script-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    if (context.Request.Path.StartsWithSegments("/api")) context.Response.Headers.CacheControl = "no-store";
    try
    {
        if (edgeHeader.Length > 0 && (context.Request.Path.StartsWithSegments("/api/frame") || context.Request.Path == "/api/enroll"))
        {
            var supplied = context.Request.Headers[edgeHeader];
            if (supplied.Count != 1 || supplied[0] is not string value || value.Length > 4096 || !Security.Equal(Security.Hash(value), edgeHash)) throw new ApiException(403, "Device proxy authentication required.");
        }
        if (context.Request.Path.StartsWithSegments("/api/admin"))
        {
            context.Items["administrator"] = administrator.Authenticate(Bearer(context));
        }
        else if (context.Request.Path.StartsWithSegments("/api/frame"))
        {
            string hash = Security.Hash(Bearer(context));
            var frame = store.Authenticate(hash) ?? throw new ApiException(401, "Device authentication required.");
            context.Items["frameId"] = frame.Id;
            context.Items["tokenHash"] = hash;
        }
        if (context.Request.ContentLength > 64 * 1024 && context.Request.Path != "/api/admin/releases") throw new ApiException(413, "JSON request is too large.");
        if (context.Request.Path.StartsWithSegments("/api") && context.Request.Path != "/api/admin/releases")
        {
            var feature = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = 64 * 1024;
        }
        await next(context);
    }
    catch (ApiException e) { await Error(context, e.Status, e.Message); }
    catch (BadHttpRequestException e) { await Error(context, e.StatusCode, "Invalid request body."); }
    catch (JsonException) { await Error(context, 400, "Invalid JSON request."); }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { await Error(context, 502, "Photo service is unavailable. Previously cached photos can continue playing."); }
    catch (Exception e)
    {
        // Log type only: upstream exception messages can contain private URLs or credentials.
        app.Logger.LogError("Controller request failed: {FailureType}", e.GetType().Name);
        await Error(context, 500, "The controller could not complete the request.");
    }
});

app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));
app.MapPost("/api/admin/access-key", (ReplaceAdministratorKey request, HttpContext context) =>
{
    var session = (AdministratorAccess.Session)context.Items["administrator"]!;
    long generation = administrator.Replace(session, request);
    return Results.Ok(new { changed = true, generation });
});
app.MapGet("/api/admin/health", async (CancellationToken ct) =>
{
    using var account = sources.Acquire();
    var library = account.Library;
    bool reachable = false;
    if (library.Configured) try { await library.Albums(ct); reachable = true; } catch (Exception e) when (e is ApiException or HttpRequestException or TaskCanceledException) { }
    return Results.Ok(new { immichConfigured = library.Configured, immichReachable = reachable, mode = library.Mode });
});
app.MapGet("/api/admin/sources", () => Results.Ok(store.Snapshot().Sources.Select(source =>
{
    using var account = sources.Acquire(source.Id);
    return account.Source.Public(account.Library.Configured);
}).ToArray()));
app.MapPost("/api/admin/sources", async (CreateSource request, CancellationToken ct) =>
{
    string name = Security.Name(request.Name), key = SourceLibraries.Key(request.ApiKey);
    await sources.Validate(key, ct);
    var source = new Source { Name = name, ApiKey = key };
    store.Change(db => { if (db.Sources.Count >= 100) throw new ApiException(400, "Pilot limit is 100 source accounts."); db.Sources.Add(source); return true; });
    return Results.Created("/api/admin/sources/" + source.Id, source.Public(true));
});
app.MapPatch("/api/admin/sources/{id}", async (string id, JsonElement patch, CancellationToken ct) =>
{
    id = Security.Id(id);
    if (patch.ValueKind != JsonValueKind.Object || patch.EnumerateObject().Any(p => p.Name is not ("name" or "apiKey"))) throw new ApiException(400, "Expected source account name or API key.");
    var prior = store.Snapshot().Sources.FirstOrDefault(s => s.Id == id) ?? throw new ApiException(404, "Source account not found.");
    string name = patch.TryGetProperty("name", out var nameValue) ? Security.Name(Security.String(nameValue)) : prior.Name;
    bool keyChanged = patch.TryGetProperty("apiKey", out var keyValue);
    if (keyChanged && id == Source.DefaultId) throw new ApiException(400, "The default source API key is configured on the server.");
    string? key = keyChanged ? SourceLibraries.Key(Security.String(keyValue)) : prior.ApiKey;
    if (keyChanged) await sources.Validate(key!, ct);
    var updated = store.Change(db =>
    {
        int index = db.Sources.FindIndex(s => s.Id == id);
        if (index < 0 || db.Sources[index].Version != prior.Version) throw new ApiException(409, "Source account changed; retry the request.");
        var result = prior with { Name = name, ApiKey = key, CollectionId = keyChanged ? Guid.NewGuid().ToString() : prior.CollectionId, Version = prior.Version + 1 };
        db.Sources[index] = result;
        if (keyChanged)
            for (int i = 0; i < db.Frames.Count; i++)
                if (db.Frames[i].SourceId == id) db.Frames[i] = HiddenPolicy.Reset(db.Frames[i], result.CollectionId) with { ConfigVersion = db.Frames[i].ConfigVersion + 1 };
        return result;
    });
    sources.Prune();
    using var account = sources.Acquire(id);
    return Results.Ok(updated.Public(account.Library.Configured));
});
app.MapDelete("/api/admin/sources/{id}", (string id) =>
{
    id = Security.Id(id);
    if (id == Source.DefaultId) throw new ApiException(409, "The default source account cannot be removed.");
    store.Change(db =>
    {
        if (db.Frames.Any(f => f.SourceId == id)) throw new ApiException(409, "This source account is assigned to a frame.");
        if (db.Sources.RemoveAll(s => s.Id == id) == 0) throw new ApiException(404, "Source account not found.");
        return true;
    });
    sources.Prune();
    return Results.NoContent();
});
app.MapGet("/api/admin/frames", () => Results.Ok(store.Snapshot().Frames.Select(f => f.Public())));
app.MapGet("/api/admin/frames/{id}", (string id) => Results.Ok(store.Frame(Security.Id(id)).Public()));
app.MapPost("/api/admin/frames", (CreateFrame request) =>
{
    string token = Security.Token();
    var frame = new Frame { Name = Security.Name(request.Name), SourceId = request.SourceId is null ? Source.DefaultId : Security.Id(request.SourceId), TokenHash = Security.Hash(token) };
    store.Change(db => { if (db.Frames.Count >= 100) throw new ApiException(400, "Pilot limit is 100 frames."); if (!db.Sources.Any(s => s.Id == frame.SourceId)) throw new ApiException(400, "Unknown source account."); db.Frames.Add(frame); return true; });
    return Results.Created("/api/admin/frames/" + frame.Id, new { frame = frame.Public(), token });
});
app.MapPatch("/api/admin/frames/{id}", async (string id, JsonElement patch, CancellationToken ct) =>
{
    id = Security.Id(id);
    if (patch.ValueKind != JsonValueKind.Object) throw new ApiException(400, "Expected a frame object.");
    foreach (var property in patch.EnumerateObject())
        if (property.Name is not ("name" or "sourceId" or "albumIds" or "photoIds" or "settings" or "releaseId")) throw new ApiException(400, "Unknown frame property.");
    var prior = store.Frame(id);
    string sourceId = patch.TryGetProperty("sourceId", out var sourceValue) ? Security.Id(Security.String(sourceValue)) : prior.SourceId;
    using var account = sources.Acquire(sourceId);
    var library = account.Library;
    bool sourceChanged = sourceId != prior.SourceId;
    string[]? albumIds = patch.TryGetProperty("albumIds", out var albums) ? Security.Ids(albums, Frame.MaxAlbumAssignments, "albumIds") : null;
    string[]? photoIds = patch.TryGetProperty("photoIds", out var photos) ? Security.Ids(photos, Frame.MaxPhotoAssignments, "photoIds") : null;
    if (albumIds is { Length: > 0 })
    {
        var accessible = (await library.Albums(ct)).Select(a => a.Id).ToHashSet();
        if (albumIds.Any(a => !accessible.Contains(a))) throw new ApiException(400, "One or more albums are unavailable to the source account.");
    }
    if (photoIds is not null)
        foreach (var photoId in photoIds)
            if (await library.Photo(photoId, ct) is null) throw new ApiException(400, "One or more selections are not available photos.");
    var result = store.Change(db =>
    {
        int index = db.Frames.FindIndex(f => f.Id == id);
        if (index < 0) throw new ApiException(404, "Frame not found.");
        var old = db.Frames[index];
        if (old.ConfigVersion != prior.ConfigVersion || !db.Sources.Any(s => s.Id == sourceId && s.CollectionId == account.Source.CollectionId)) throw new ApiException(409, "Frame or source account changed; retry the request.");
        string? releaseId = old.ReleaseId;
        if (patch.TryGetProperty("releaseId", out var release))
        {
            releaseId = release.ValueKind == JsonValueKind.Null ? null : Security.Id(Security.String(release));
            if (releaseId is not null && !db.Releases.Any(r => r.Id == releaseId)) throw new ApiException(400, "Unknown app release.");
        }
        var settings = old.Settings;
        if (patch.TryGetProperty("settings", out var settingsPatch))
        {
            if (settingsPatch.ValueKind != JsonValueKind.Object) throw new ApiException(400, "Settings must be an object.");
            var merged = JsonSerializer.SerializeToNode(settings, Security.Json)!.AsObject();
            foreach (var property in settingsPatch.EnumerateObject())
            {
                if (!merged.ContainsKey(property.Name) || property.Value.ValueKind == JsonValueKind.Null) throw new ApiException(400, "Unknown or null setting.");
                merged[property.Name] = JsonNode.Parse(property.Value.GetRawText());
            }
            settings = merged.Deserialize<FrameSettings>(Security.Json)!;
            settings.Validate();
        }
        string[] nextAlbums = albumIds ?? (sourceChanged ? [] : old.AlbumIds), nextPhotos = photoIds ?? (sourceChanged ? [] : old.PhotoIds);
        var assignedAt = DateTimeOffset.UtcNow;
        string nextSeed = CachePolicy.NextSelectionSeed(old, sourceId, nextAlbums, nextPhotos);
        bool reshuffle = nextSeed != old.CacheSelectionSeed;
        var basis = sourceChanged ? HiddenPolicy.Reset(old, account.Source.CollectionId) : old;
        return db.Frames[index] = basis with
        {
            Name = patch.TryGetProperty("name", out var name) ? Security.Name(Security.String(name)) : old.Name,
            SourceId = sourceId, AlbumIds = nextAlbums, PhotoIds = nextPhotos,
            CacheSelectionSeed = nextSeed,
            CacheSkippedPhotos = reshuffle ? [] : old.CacheSkippedPhotos,
            CacheSkipCollectionId = reshuffle ? null : old.CacheSkipCollectionId,
            AlbumAssignedAt = CachePolicy.AssignmentTimes(old.AlbumIds, nextAlbums, old.AlbumAssignedAt, assignedAt, sourceChanged),
            PhotoAssignedAt = CachePolicy.AssignmentTimes(old.PhotoIds, nextPhotos, old.PhotoAssignedAt, assignedAt, sourceChanged),
            Settings = settings, ReleaseId = releaseId, ConfigVersion = old.ConfigVersion + 1
        };
    });
    return Results.Ok(result.Public());
});
app.MapPost("/api/admin/frames/{id}/rotate-token", (string id) =>
{
    string token = Security.Token();
    store.Update(Security.Id(id), old => old with { TokenHash = Security.Hash(token), EnrollmentHash = null, EnrollmentExpiresAt = null, LastSeen = null });
    return Results.Ok(new { token });
});
app.MapDelete("/api/admin/frames/{id}", (string id) =>
{
    id = Security.Id(id);
    store.Change(db => { if (db.Frames.RemoveAll(f => f.Id == id) == 0) throw new ApiException(404, "Frame not found."); return true; });
    return Results.NoContent();
});
app.MapPost("/api/admin/frames/{id}/enrollment", (string id) =>
{
    const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    var code = string.Concat(Enumerable.Range(0, 12).Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]));
    var expiresAt = DateTimeOffset.UtcNow.AddMinutes(15);
    store.Update(Security.Id(id), old => old with { EnrollmentHash = Security.Hash(code), EnrollmentExpiresAt = expiresAt });
    return Results.Ok(new { code, expiresAt });
});
app.MapPost("/api/enroll", (EnrollRequest request, HttpContext context) =>
{
    limiter.Check(context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
    var code = (request.Code ?? "").Replace("-", "").Replace(" ", "").ToUpperInvariant();
    if (code.Length != 12) throw new ApiException(401, "Enrollment code is invalid or expired.");
    string hash = Security.Hash(code), token = Security.Token();
    var enrolled = store.Change(db =>
    {
        int index = db.Frames.FindIndex(f => f.EnrollmentHash is not null && f.EnrollmentExpiresAt > DateTimeOffset.UtcNow && Security.Equal(f.EnrollmentHash, hash));
        if (index < 0) throw new ApiException(401, "Enrollment code is invalid or expired.");
        return db.Frames[index] = db.Frames[index] with { TokenHash = Security.Hash(token), EnrollmentHash = null, EnrollmentExpiresAt = null, LastSeen = null };
    });
    return Results.Ok(new { frameId = enrolled.Id, enrolled.Name, deviceToken = token });
});

app.MapGet("/api/admin/library/albums", async (string? sourceId, CancellationToken ct) =>
{
    using var account = sources.Acquire(sourceId); var albums = await account.Library.Albums(ct); sources.EnsureCurrent(account.Source); return Results.Ok(albums);
});
app.MapGet("/api/admin/library/photos", async (string albumId, string? sourceId, CancellationToken ct) =>
{
    using var account = sources.Acquire(sourceId); var photos = await account.Library.AlbumPhotos(Security.Id(albumId), ct); sources.EnsureCurrent(account.Source); return Results.Ok(photos);
});
app.MapGet("/api/admin/library/photos/{id}/thumbnail", async (string id, string? sourceId, CancellationToken ct) =>
{
    using var account = sources.Acquire(sourceId); var media = await account.Library.Preview(Security.Id(id), ct); sources.EnsureCurrent(account.Source); return Results.File(media.Bytes, media.ContentType);
});

app.MapGet("/api/admin/releases", () => Results.Ok(store.Snapshot().Releases.OrderByDescending(r => r.VersionCode)));
app.MapGet("/api/admin/releases/{id}/download", (string id) =>
{
    id = Security.Id(id);
    var release = store.Snapshot().Releases.FirstOrDefault(r => r.Id == id) ?? throw new ApiException(404, "Release not found.");
    string path = Path.Combine(store.ReleaseDirectory, id + ".apk");
    if (!File.Exists(path)) throw new ApiException(404, "Release file is unavailable.");
    return Results.File(path, "application/vnd.android.package-archive", fileDownloadName: $"Family-Frame-build-{release.VersionCode}.apk", enableRangeProcessing: false);
});
app.MapPost("/api/admin/releases", async (int versionCode, string versionName, HttpContext context) =>
{
    if (versionCode <= 0 || string.IsNullOrWhiteSpace(versionName) || versionName.Length > 80 || versionName.Any(char.IsControl)) throw new ApiException(400, "Invalid release version.");
    byte[] bytes = await ImmichLibrary.ReadBounded(context.Request.Body, 64 * 1024 * 1024, context.RequestAborted);
    try
    {
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        if (archive.Entries.Count > 20000 || archive.GetEntry("AndroidManifest.xml") is null || archive.GetEntry("classes.dex") is null) throw new InvalidDataException();
    }
    catch (InvalidDataException) { throw new ApiException(400, "Release must be an Android APK. Device verifies package, version and signing certificate before install."); }
    var release = new Release(Guid.NewGuid().ToString(), versionCode, versionName, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), bytes.LongLength, DateTimeOffset.UtcNow);
    string path = Path.Combine(store.ReleaseDirectory, release.Id + ".apk");
    try
    {
        await File.WriteAllBytesAsync(path, bytes, context.RequestAborted);
        store.Change(db =>
        {
            if (db.Releases.Count >= 100 || db.Releases.Any(r => r.VersionCode == versionCode)) throw new ApiException(400, "Release version already exists or release limit reached.");
            db.Releases.Add(release); return true;
        });
    }
    catch { if (File.Exists(path)) File.Delete(path); throw; }
    return Results.Created("/api/admin/releases", release);
});

app.MapGet("/api/frame/manifest", async (HttpContext context) =>
{
    var frame = Current(context, store);
    using var account = sources.Acquire(frame.SourceId);
    var assigned = await CachePolicy.Eligible(frame, account.Library, context.RequestAborted);
    var photos = assigned.Select(frame, account.Source.CollectionId);
    var hiddenState = HiddenPolicy.State(frame, account.Source.CollectionId, assigned);
    frame = Unchanged(context, store, frame);
    var release = store.Snapshot().Releases.FirstOrDefault(r => r.Id == frame.ReleaseId);
    var update = release is null ? null : new { release.Id, release.VersionCode, release.VersionName, release.Sha256, release.SizeBytes, downloadUrl = "/api/frame/releases/" + release.Id + "/apk" };
    var outputPhotos = photos.Select((p, priority) => new { p.Id, p.AlbumName, p.TakenAt, p.Description, p.MediaRevision,
        focusRegion = focusService.GetOrQueue(frame, account.Source, p), cachePriority = priority,
        imageUrl = "/api/frame/photos/" + p.Id + "?collectionId=" + account.Source.CollectionId + (p.MediaRevision is null ? "" : "&mediaRevision=" + p.MediaRevision) }).ToArray();
    sources.EnsureCurrent(account.Source);
    Unchanged(context, store, frame);
    string revision = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { frame.ConfigVersion, account.Source.CollectionId, photos = outputPhotos, hiddenState, frame.Settings, update }, Security.Json))).ToLowerInvariant();
    return Results.Ok(new { frameId = frame.Id, collectionId = account.Source.CollectionId, frame.Name, revision, frame.Settings, photos = outputPhotos, hiddenState, update });
});
app.MapPost("/api/frame/timezone", (TimezoneRequest request, HttpContext context) =>
{
    var frame = Current(context, store);
    var updated = store.Update(frame.Id, current =>
    {
        var settings = current.Settings with { Timezone = request.Timezone };
        settings.Validate();
        return current with { Settings = settings, ConfigVersion = current.ConfigVersion + 1 };
    });
    return Results.Ok(new { timezone = updated.Settings.Timezone });
});
app.MapPost("/api/frame/playback-order", (PlaybackOrderRequest request, HttpContext context) =>
{
    var frame = Current(context, store);
    var updated = store.Update(frame.Id, current =>
    {
        var settings = current.Settings with { Order = request.Order };
        settings.Validate();
        return current with { Settings = settings, ConfigVersion = current.ConfigVersion + 1 };
    });
    return Results.Ok(new { order = updated.Settings.Order });
});
app.MapPost("/api/frame/cache/replace", async (CacheReplaceRequest request, HttpContext context) =>
{
    var frame = Current(context, store);
    string collectionId = Security.Id(request.CollectionId), photoId = Security.Id(request.PhotoId);
    using var account = sources.Acquire(frame.SourceId);
    if (collectionId != account.Source.CollectionId) throw new ApiException(409, "Photo collection changed; refresh the manifest.");
    var assigned = await CachePolicy.Eligible(frame, account.Library, context.RequestAborted);
    bool already = frame.CacheSkipCollectionId == collectionId && frame.CacheSkippedPhotos.Contains(photoId);
    if (!already && !assigned.Select(frame, collectionId).Any(p => p.Id == photoId)) throw new ApiException(404, "Photo is no longer in the cache selection.");
    sources.EnsureCurrent(account.Source);
    store.Change(db =>
    {
        int index = db.Frames.FindIndex(f => f.Id == frame.Id);
        if (index < 0) throw new ApiException(404, "Frame not found.");
        var current = db.Frames[index];
        if (current.ConfigVersion != frame.ConfigVersion || !db.Sources.Any(s => s.Id == frame.SourceId && s.CollectionId == collectionId)) throw new ApiException(409, "Frame changed; refresh and retry.");
        string[] skipped = current.CacheSkipCollectionId == collectionId ? current.CacheSkippedPhotos : [];
        if (skipped.Contains(photoId)) return true;
        if (skipped.Length >= 1000) throw new ApiException(422, "Cache replacement limit reached. Change the assigned selection to start a fresh sample.");
        db.Frames[index] = current with { CacheSkipCollectionId = collectionId, CacheSkippedPhotos = [.. skipped, photoId], ConfigVersion = current.ConfigVersion + 1 };
        return true;
    });
    return Results.Ok(new { removed = true });
});
app.MapGet("/api/frame/photos/{id}", async (string id, string? collectionId, string? mediaRevision, HttpContext context) =>
{
    id = Security.Id(id);
    var frame = Current(context, store);
    using var account = sources.Acquire(frame.SourceId);
    if (collectionId != account.Source.CollectionId) throw new ApiException(409, "Photo collection changed; refresh the manifest.");
    if (!(await CachePolicy.Select(frame, account.Library, context.RequestAborted, account.Source.CollectionId)).Any(p => p.Id == id)) throw new ApiException(404, "Photo is not assigned to this frame.");
    var media = await account.Library.Preview(id, context.RequestAborted, mediaRevision);
    Unchanged(context, store, frame);
    return Results.File(media.Bytes, media.ContentType);
});
app.MapPost("/api/frame/hidden", async (HiddenRequest request, HttpContext context) =>
{
    if (request.Hidden is not bool desired) throw new ApiException(400, "The desired hidden state is required.");
    string collectionId = Security.Id(request.CollectionId), photoId = Security.Id(request.PhotoId);
    var frame = Current(context, store);
    using var account = sources.Acquire(frame.SourceId);
    if (collectionId != account.Source.CollectionId) throw new ApiException(409, "Photo collection changed; refresh the manifest.");
    if (desired && !HiddenPolicy.Matches(frame, collectionId, photoId, true))
    {
        var assigned = await CachePolicy.Eligible(frame, account.Library, context.RequestAborted);
        if (assigned.Find(photoId) is null || await account.Library.Photo(photoId, context.RequestAborted, true) is null)
            throw new ApiException(404, "Photo is not currently available to this frame.");
    }
    var updated = store.Change(db =>
    {
        int index = db.Frames.FindIndex(item => item.Id == frame.Id);
        if (index < 0 || !Security.Equal(db.Frames[index].TokenHash, (string)context.Items["tokenHash"]!)) throw new ApiException(401, "Device authentication required.");
        var current = db.Frames[index];
        if (current.SourceId != frame.SourceId || !db.Sources.Any(source => source.Id == current.SourceId && source.CollectionId == collectionId))
            throw new ApiException(409, "Photo collection changed; refresh the manifest.");
        // Idempotent retries can acknowledge a state already reached by another
        // request without touching timestamps/version, even after unassignment.
        if (HiddenPolicy.Matches(current, collectionId, photoId, desired)) return current;
        if (current.ConfigVersion != frame.ConfigVersion) throw new ApiException(409, "Frame configuration changed; retry synchronization.");
        return db.Frames[index] = HiddenPolicy.Set(current, collectionId, photoId, desired, DateTimeOffset.UtcNow);
    });
    return Results.Ok(new { collectionId, hiddenVersion = updated.HiddenVersion, photoId, hidden = desired });
});
app.MapGet("/api/frame/hidden", async (string? collectionId, int? offset, int? limit, HttpContext context) =>
{
    var frame = Current(context, store);
    using var account = sources.Acquire(frame.SourceId);
    if (collectionId != account.Source.CollectionId) throw new ApiException(409, "Photo collection changed; refresh the manifest.");
    int start = offset ?? 0, count = limit ?? 6;
    if (start is < 0 or > HiddenPolicy.Limit || count is < 1 or > 12) throw new ApiException(400, "Hidden photo page is outside its supported range.");
    var assigned = await CachePolicy.Eligible(frame, account.Library, context.RequestAborted);
    sources.EnsureCurrent(account.Source); Unchanged(context, store, frame);
    return Results.Ok(HiddenPolicy.Page(frame, collectionId, assigned, start, count));
});
app.MapGet("/api/frame/hidden/{id}/preview", async (string id, string? collectionId, string? mediaRevision, HttpContext context) =>
{
    id = Security.Id(id);
    var frame = Current(context, store);
    using var account = sources.Acquire(frame.SourceId);
    if (collectionId != account.Source.CollectionId) throw new ApiException(409, "Photo collection changed; refresh the manifest.");
    if (!HiddenPolicy.Entries(frame, collectionId).ContainsKey(id)) throw new ApiException(404, "Photo is not hidden on this frame.");
    var assigned = await CachePolicy.Eligible(frame, account.Library, context.RequestAborted);
    var photo = assigned.Find(id) ?? throw new ApiException(404, "Photo is not currently available to this frame.");
    if (photo.MediaRevision is not null && mediaRevision != photo.MediaRevision) throw new ApiException(409, "Photo changed; refresh hidden photos.");
    var media = await account.Library.Preview(id, context.RequestAborted, mediaRevision);
    sources.EnsureCurrent(account.Source); Unchanged(context, store, frame);
    return Results.File(media.Bytes, media.ContentType);
});
app.MapPost("/api/frame/heartbeat", (Heartbeat heartbeat, HttpContext context) =>
{
    heartbeat.Validate();
    var frame = Current(context, store);
    store.Update(frame.Id, old => { if (!Security.Equal(old.TokenHash, (string)context.Items["tokenHash"]!)) throw new ApiException(401, "Device authentication required."); return old with { Heartbeat = heartbeat, LastSeen = DateTimeOffset.UtcNow }; });
    return Results.NoContent();
});
app.MapGet("/api/frame/releases/{id}/apk", (string id, HttpContext context) =>
{
    var frame = Current(context, store);
    id = Security.Id(id);
    if (frame.ReleaseId != id || !store.Snapshot().Releases.Any(r => r.Id == id)) throw new ApiException(404, "Release is not assigned to this frame.");
    return Results.File(Path.Combine(store.ReleaseDirectory, id + ".apk"), "application/vnd.android.package-archive", enableRangeProcessing: false);
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.Run();

static string Bearer(HttpContext context)
{
    var headers = context.Request.Headers.Authorization;
    if (headers.Count != 1 || headers[0] is not string value || !value.StartsWith("Bearer ", StringComparison.Ordinal) || value.Length is < 8 or > 520) throw new ApiException(401, "Authentication required.");
    return value[7..];
}
static Frame Current(HttpContext context, StateStore store) => store.Authenticate((string)context.Items["tokenHash"]!) ?? throw new ApiException(401, "Device authentication required.");
static Frame Unchanged(HttpContext context, StateStore store, Frame prior)
{
    var current = Current(context, store);
    if (current.ConfigVersion != prior.ConfigVersion) throw new ApiException(409, "Frame configuration changed; retry synchronization.");
    return current;
}
static async Task Error(HttpContext context, int status, string message)
{
    if (context.Response.HasStarted) return;
    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(new { error = message });
}

sealed class EnrollmentLimiter
{
    private readonly object gate = new();
    private readonly Dictionary<string, int> perAddress = [];
    private DateTimeOffset resetAt = DateTimeOffset.UtcNow.AddMinutes(1);
    private int total;
    public void Check(string address)
    {
        lock (gate)
        {
            if (DateTimeOffset.UtcNow >= resetAt) { perAddress.Clear(); total = 0; resetAt = DateTimeOffset.UtcNow.AddMinutes(1); }
            if (++total > 120) throw new ApiException(429, "Too many enrollment attempts. Try again in a minute.");
            int count = perAddress.GetValueOrDefault(address) + 1;
            perAddress[address] = count;
            if (count > 12) throw new ApiException(429, "Too many enrollment attempts. Try again in a minute.");
        }
    }
}
