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
var latest = new LatestPlayback(Path.GetDirectoryName(store.ReleaseDirectory)!);
var administrator = new AdministratorAccess(store, builder.Configuration["Frame:AdminToken"] ?? "");
bool fixtures = string.Equals(builder.Configuration["Frame:Mode"], "Fixtures", StringComparison.OrdinalIgnoreCase);
if (fixtures && !builder.Environment.IsDevelopment()) throw new InvalidOperationException("Fixture mode requires the explicit Development environment.");
var sources = new SourceLibraries(store, builder.Configuration, fixtures);
builder.Services.AddSingleton(store);
builder.Services.AddSingleton(sources);
builder.Services.AddSingleton<RemoteControl>();
builder.Services.AddSingleton<WeatherService>();
builder.Services.AddSingleton<ReleaseCatalog>();
builder.Services.AddSingleton<GitHubReleaseMirror>();
builder.Services.AddHostedService(services=>services.GetRequiredService<GitHubReleaseMirror>());
builder.Services.AddSingleton<LocationSearchService>();
builder.Services.AddSingleton<FaceFocusService>();
builder.Services.AddHostedService(services => services.GetRequiredService<FaceFocusService>());
var limiter = new EnrollmentLimiter();
var releaseGate = store.ReleaseGate;
var app = builder.Build();
var focusService = app.Services.GetRequiredService<FaceFocusService>();
var remote = app.Services.GetRequiredService<RemoteControl>();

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
        if (context.Request.ContentLength > 1024 * 1024 && context.Request.Path != "/api/admin/releases" && context.Request.Path != "/api/frame/remote/screen") throw new ApiException(413, "JSON request is too large.");
        if (context.Request.Path.StartsWithSegments("/api") && context.Request.Path != "/api/admin/releases")
        {
            var feature = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = context.Request.Path == "/api/frame/remote/screen" ? 2 * 1024 * 1024 : 1024 * 1024;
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
app.MapGet("/api/frame/weather",async(HttpContext context,bool? refresh,WeatherService weather,CancellationToken ct)=>{string id=(string)context.Items["frameId"]!;return Results.Ok(await weather.Get(store.Frame(id).Settings,ct,refresh==true));});
app.MapGet("/api/frame/locations",async(string? query,LocationSearchService locations,CancellationToken ct)=>Results.Ok(await locations.Search(query,ct)));
app.MapGet("/api/admin/locations",async(string? query,LocationSearchService locations,CancellationToken ct)=>Results.Ok(await locations.Search(query,ct)));
app.MapGet("/api/admin/frames/{id}/weather",async(string id,bool? refresh,WeatherService weather,CancellationToken ct)=>Results.Ok(await weather.Get(store.Frame(Security.Id(id)).Settings,ct,refresh==true)));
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
                if (FrameLibraries.Contains(db.Frames[i], id)) db.Frames[i] = HiddenPolicy.Reset(db.Frames[i], FrameLibraries.Collection(db.Frames[i], db)) with {
                    LatestAccess = db.Frames[i].Settings.LatestAlbum.StartsWith(id + "~", StringComparison.Ordinal)
                        ? "shared" : db.Frames[i].LatestAccess,
                    ConfigVersion = db.Frames[i].ConfigVersion + 1 };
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
        if (db.Frames.Any(f => FrameLibraries.Contains(f, id))) throw new ApiException(409, "This source account is assigned to a frame.");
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
app.MapGet("/api/admin/frames/{id}/latest-album", async (string id, string choice, CancellationToken ct) =>
{
    var frame = store.Frame(Security.Id(id));
    var (source, album) = LatestPlayback.Parse(choice);
    var selection = FrameLibraries.Selections(frame).FirstOrDefault(l => l.SourceId == source)
        ?? throw new ApiException(400, "Choose an attached library.");
    using var lease = sources.Acquire(source);
    string scope = await LatestPlayback.SelectionScope(selection, album, lease.Library, ct);
    sources.EnsureCurrent(lease.Source);
    return Results.Ok(new { scope });
});
app.MapPatch("/api/admin/frames/{id}", async (string id, JsonElement patch, CancellationToken ct) =>
{
    id = Security.Id(id);
    if (patch.ValueKind != JsonValueKind.Object) throw new ApiException(400, "Expected a frame object.");
    foreach (var property in patch.EnumerateObject())
        if (property.Name is not ("name" or "sourceId" or "albumIds" or "photoIds" or "settings" or "releaseId" or "allowUnapproved" or "expectedLatestAccess")) throw new ApiException(400, "Unknown frame property.");
    var prior = store.Frame(id);
    if(prior.Libraries is not null && patch.EnumerateObject().Any(p=>p.Name is "sourceId" or "albumIds" or "photoIds"))throw new ApiException(409,"Use this frame's library selections to change photo assignments.");
    string sourceId = patch.TryGetProperty("sourceId", out var sourceValue) ? Security.Id(Security.String(sourceValue)) : prior.SourceId;
    using var account = sources.Acquire(sourceId);
    var library = account.Library;
    bool sourceChanged = sourceId != prior.SourceId;
    string[]? albumIds = patch.TryGetProperty("albumIds", out var albums) ? Security.Ids(albums, store.Snapshot().Policy.MaxAlbumAssignments, "albumIds") : null;
    string[]? photoIds = patch.TryGetProperty("photoIds", out var photos) ? Security.Ids(photos, store.Snapshot().Policy.MaxPhotoAssignments, "photoIds") : null;
    if (albumIds is { Length: > 0 })
    {
        var accessible = (await library.Albums(ct)).Select(a => a.Id).ToHashSet();
        if (albumIds.Any(a => !accessible.Contains(a))) throw new ApiException(400, "One or more albums are unavailable to the source account.");
    }
    if (photoIds is not null)
        foreach (var photoId in photoIds)
            if (await library.Photo(photoId, ct) is null) throw new ApiException(400, "One or more selections are not available photos.");
    // Resolve only an explicit administrator selection. Other edits and old saved
    // Camera Uploads filters cannot silently expand a frame's access.
    string access = sourceChanged ? "shared" : prior.LatestAccess;
    Source? checkedSource = null;
    if (patch.TryGetProperty("settings", out var changes) && changes.ValueKind == JsonValueKind.Object &&
        changes.TryGetProperty("latestAlbum", out var pick))
    {
        string choice = Security.String(pick) ?? throw new ApiException(400, "Choose an album or all assigned photos.");
        access = "shared";
        if (choice.Length != 0)
        {
            var (source, album) = LatestPlayback.Parse(choice);
            var selection = prior.Libraries is null
                ? new LibrarySelection { SourceId = sourceId, AlbumIds = albumIds ?? (sourceChanged ? [] : prior.AlbumIds),
                    PhotoIds = photoIds ?? (sourceChanged ? [] : prior.PhotoIds) }
                : prior.Libraries.FirstOrDefault(l => l.SourceId == source);
            if (selection?.SourceId != source) throw new ApiException(400, "Choose an attached library.");
            using var lease = sources.Acquire(source);
            checkedSource = lease.Source;
            access = await LatestPlayback.SelectionScope(selection, album, lease.Library, ct);
        }
        if (patch.TryGetProperty("expectedLatestAccess", out var expected) && Security.String(expected) != access)
            throw new ApiException(409, "Album sharing changed. Choose the album again to review its access.");
    }
    var result = store.Change(db =>
    {
        int index = db.Frames.FindIndex(f => f.Id == id);
        if (checkedSource is not null && !db.Sources.Any(s => s.Id == checkedSource.Id && s.CollectionId == checkedSource.CollectionId))
            throw new ApiException(409, "The selected library changed. Choose the album again.");
        if (index < 0) throw new ApiException(404, "Frame not found.");
        var old = db.Frames[index];
        if (old.ConfigVersion != prior.ConfigVersion || !db.Sources.Any(s => s.Id == sourceId && s.CollectionId == account.Source.CollectionId)) throw new ApiException(409, "Frame or source account changed; retry the request.");
        string? releaseId = old.ReleaseId, testReleaseId = old.TestReleaseId;
        bool assigning = patch.TryGetProperty("releaseId", out var release);
        bool testing = patch.TryGetProperty("allowUnapproved", out var allow);
        if (testing && (!assigning || release.ValueKind != JsonValueKind.String || allow.ValueKind != JsonValueKind.True))
            throw new ApiException(400, "Test deployment requires one specific release.");
        if (assigning)
        {
            releaseId = release.ValueKind == JsonValueKind.Null ? null : Security.Id(Security.String(release));
            testReleaseId = null;
            if (releaseId is not null)
            {
                var selected = db.Releases.FirstOrDefault(r => r.Id == releaseId)
                    ?? throw new ApiException(400, "Unknown app release.");
                if (!selected.Approved && !testing)
                    throw new ApiException(409, "Choose test deployment to offer an unapproved build to this frame.");
                if (!File.Exists(Path.Combine(store.ReleaseDirectory, releaseId + ".apk")))
                    throw new ApiException(409, "The local APK is unavailable. Synchronize the release again.");
                if (!selected.Approved) testReleaseId = releaseId;
            }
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
        var updated = basis with
        {
            Name = patch.TryGetProperty("name", out var name) ? Security.Name(Security.String(name)) : old.Name,
            SourceId = sourceId, AlbumIds = nextAlbums, PhotoIds = nextPhotos,
            CacheSelectionSeed = nextSeed,
            CacheSkippedPhotos = reshuffle ? [] : old.CacheSkippedPhotos,
            CacheSkipCollectionId = reshuffle ? null : old.CacheSkipCollectionId,
            AlbumAssignedAt = CachePolicy.AssignmentTimes(old.AlbumIds, nextAlbums, old.AlbumAssignedAt, assignedAt, sourceChanged),
            PhotoAssignedAt = CachePolicy.AssignmentTimes(old.PhotoIds, nextPhotos, old.PhotoAssignedAt, assignedAt, sourceChanged),
            Settings = settings, LatestAccess = access, ReleaseId = releaseId, TestReleaseId = testReleaseId,
            UpdatePinned = assigning ? releaseId is not null : old.UpdatePinned, ConfigVersion = old.ConfigVersion + 1
        };
        return db.Frames[index] = updated;
    });
    return Results.Ok(result.Public());
});
app.MapPut("/api/admin/frames/{id}/libraries", async (string id, JsonElement request, CancellationToken ct) =>
{
    id = Security.Id(id);var prior=store.Frame(id);
    LibrarySelection[]? selections;Dictionary<string,LibraryPlaybackSettings>? overrides=null;
    if(request.ValueKind==JsonValueKind.Array)selections=request.Deserialize<LibrarySelection[]>(Security.Json);
    else if(request.ValueKind==JsonValueKind.Object&&request.TryGetProperty("libraries",out var libraries))
    {
        if(request.EnumerateObject().Any(p=>p.Name is not("libraries" or "libraryOverrides")))throw new ApiException(400,"Unknown library setting.");
        selections=libraries.Deserialize<LibrarySelection[]>(Security.Json);
        if(request.TryGetProperty("libraryOverrides",out var values))overrides=values.Deserialize<Dictionary<string,LibraryPlaybackSettings>>(Security.Json)??throw new ApiException(400,"Library overrides cannot be null.");
    }
    else throw new ApiException(400,"Expected library selections and optional slideshow overrides.");
    if(selections is null || selections.Length is <1 or >100 || selections.Any(x=>x is null || x.AlbumIds is null || x.PhotoIds is null))throw new ApiException(400,"Select between one and100 libraries.");
    if(overrides is not null){(prior.Settings with{LibraryOverrides=overrides}).Validate();if(overrides.Keys.Any(key=>!selections.Any(s=>s.SourceId==key)))throw new ApiException(400,"Slideshow overrides must belong to selected libraries.");}
    if(selections.Select(x=>x.SourceId).Distinct().Count()!=selections.Length)throw new ApiException(400,"Duplicate library selection.");
    if(selections.Sum(x=>(long)x.AlbumIds.Length)>store.Snapshot().Policy.MaxAlbumAssignments || selections.Sum(x=>(long)x.PhotoIds.Length)>store.Snapshot().Policy.MaxPhotoAssignments)throw new ApiException(400,"Assignment limits apply across all selected libraries.");
    var normalized=new List<LibrarySelection>();var generations=new Dictionary<string,string>();
    foreach(var selection in selections)
    {
        using var account=sources.Acquire(Security.Id(selection.SourceId));generations.Add(account.Source.Id,account.Source.CollectionId);
        string[] albums=selection.AlbumIds.Select(Security.Id).Distinct().ToArray(),photos=selection.PhotoIds.Select(Security.Id).Distinct().ToArray();
        var retained=FrameLibraries.Selections(prior).FirstOrDefault(s=>s.SourceId==account.Source.Id);
        var addedAlbums=albums.Except(retained?.AlbumIds??[]).ToArray();
        if(addedAlbums.Length>0){var available=(await account.Library.Albums(ct)).Select(a=>a.Id).ToHashSet();if(addedAlbums.Any(a=>!available.Contains(a)))throw new ApiException(400,"An album is unavailable to its selected library.");}
        foreach(string photo in photos.Except(retained?.PhotoIds??[]))if(await account.Library.Photo(photo,ct) is null)throw new ApiException(400,"A photo is unavailable to its selected library.");
        sources.EnsureCurrent(account.Source);normalized.Add(selection with {SourceId=account.Source.Id,AlbumIds=albums,PhotoIds=photos});
    }
    var updated=store.Change(db=>{
        int i=db.Frames.FindIndex(f=>f.Id==id);if(i<0)throw new ApiException(404,"Frame not found.");var old=db.Frames[i];
        if(old.ConfigVersion!=prior.ConfigVersion || generations.Any(p=>!db.Sources.Any(s=>s.Id==p.Key&&s.CollectionId==p.Value)))throw new ApiException(409,"Frame or library changed; refresh and retry.");
        bool changed=FrameLibraries.Signature(FrameLibraries.Selections(old))!=FrameLibraries.Signature(normalized);
        var next=old with {Libraries=normalized.ToArray(),
            LatestAccess=normalized.Any(l=>old.Settings.LatestAlbum.StartsWith(l.SourceId+"~",StringComparison.Ordinal))?old.LatestAccess:"shared", SourceId=normalized[0].SourceId, AlbumIds=normalized[0].AlbumIds,PhotoIds=normalized[0].PhotoIds,
            Settings=overrides is null?old.Settings:old.Settings with{LibraryOverrides=overrides},
            DisabledSourceIds=FrameLibraries.KeepOneEnabled(normalized,old.DisabledSourceIds),
            CacheSelectionSeed=changed?Security.Token():old.CacheSelectionSeed,CacheSkippedPhotos=changed?[]:old.CacheSkippedPhotos,ConfigVersion=old.ConfigVersion+1};
        string collection=FrameLibraries.Collection(next,db);if(FrameLibraries.Collection(old,db)!=collection)next=HiddenPolicy.Reset(next,collection);
        return db.Frames[i]=next;
    });return Results.Ok(updated.Public());
});
app.MapPost("/api/frame/libraries",(LibraryPreferenceRequest request,HttpContext context)=>{
    var prior=Current(context,store);string sourceId=Security.Id(request.SourceId);
    var updated=store.Update(prior.Id,current=>{
        if(!Security.Equal(current.TokenHash,(string)context.Items["tokenHash"]!))throw new ApiException(401,"Device authentication required.");
        if(!FrameLibraries.Contains(current,sourceId))throw new ApiException(404,"Library is not attached to this frame.");
        var disabled=current.DisabledSourceIds.ToHashSet();if(request.Enabled)disabled.Remove(sourceId);else disabled.Add(sourceId);
        if(FrameLibraries.Selections(current).All(s=>disabled.Contains(s.SourceId)))throw new ApiException(409,"At least one library must stay enabled.");
        return current with {Libraries=FrameLibraries.Selections(current),DisabledSourceIds=disabled.Order().ToArray(),ConfigVersion=current.ConfigVersion+1};
    });return Results.Ok(new {updated.DisabledSourceIds});
});

app.MapGet("/api/admin/frames/{id}/cache",async(string id,int? offset,int? limit,CancellationToken ct)=>{
    var frame=store.Frame(Security.Id(id));using var account=sources.AcquireFrame(frame);var inventory=frame.Heartbeat?.Inventory;
    int start=offset??0,count=limit??24;if(start<0||start>1102||count is <1 or >48)throw new ApiException(400,"Invalid cache page.");
    if(inventory is null||inventory.CollectionId!=account.Source.CollectionId)return Results.Ok(new {reportedAt=frame.LastSeen,stale=true,collectionId=account.Source.CollectionId,total=0,items=Array.Empty<object>()});
    var assigned=await CachePolicy.Eligible(account.Frame,account.Library,ct);account.EnsureCurrent();
    var items=inventory.PhotoIds.Skip(start).Take(count).Select(id=>{var photo=assigned.Find(id);return photo is null?(object)new {id,available=false}:new {id,available=true,photo.AlbumName,photo.TakenAt,sourceName=photo.SourceName??account.Source.Name};}).ToArray();
    return Results.Ok(new {reportedAt=frame.LastSeen,stale=false,collectionId=account.Source.CollectionId,total=inventory.PhotoIds.Length,items});
});
app.MapGet("/api/admin/frames/{id}/cache/{photoId}/preview",async(string id,string photoId,CancellationToken ct)=>{
    var frame=store.Frame(Security.Id(id));photoId=Security.Id(photoId);using var account=sources.AcquireFrame(frame);
    if(frame.Heartbeat?.Inventory is not {} inventory||inventory.CollectionId!=account.Source.CollectionId||!inventory.PhotoIds.Contains(photoId))throw new ApiException(404,"Photo is not in the reported cache.");
    var assigned=await CachePolicy.Eligible(account.Frame,account.Library,ct);var photo=assigned.Find(photoId)??throw new ApiException(404,"Photo is no longer shared.");
    var media=await account.Library.Preview(photo.Id,ct,photo.MediaRevision);account.EnsureCurrent();return Results.File(media.Bytes,media.ContentType);
});
app.MapPost("/api/admin/frames/{id}/cache/replace",(string id,CacheReplaceRequest request)=>{
    var frame=store.Frame(Security.Id(id));string photo=Security.Id(request.PhotoId),collection=Security.Id(request.CollectionId);using var account=sources.AcquireFrame(frame);
    if(account.Source.CollectionId!=collection)throw new ApiException(409,"Cache collection changed; refresh.");
    store.Update(frame.Id,current=>{
        if(current.ConfigVersion!=frame.ConfigVersion||!account.IsCurrent(store.Snapshot()))throw new ApiException(409,"Frame changed; refresh.");
        if(current.Heartbeat?.Inventory is not {} inventory||inventory.CollectionId!=collection||!inventory.PhotoIds.Contains(photo))throw new ApiException(404,"Photo is not in the reported cache.");
        string[] skipped=current.CacheSkipCollectionId==collection?current.CacheSkippedPhotos:[];
        if(skipped.Contains(photo))return current;
        return current with {CacheSkipCollectionId=collection,CacheSkippedPhotos=[..skipped.TakeLast(999),photo],ConfigVersion=current.ConfigVersion+1};
    });return Results.Ok(new {queued=true,message="The frame removes and replaces the photo at its next successful sync."});
});

app.MapPost("/api/admin/frames/{id}/rotate-token", (string id) =>
{
    string token = Security.Token();remote.Revoke(Security.Id(id));
    store.Update(Security.Id(id), old => old with { TokenHash = Security.Hash(token), EnrollmentHash = null, EnrollmentExpiresAt = null, LastSeen = null });
    return Results.Ok(new { token });
});
app.MapDelete("/api/admin/frames/{id}", (string id) =>
{
    id = Security.Id(id);remote.Revoke(id);
    store.Change(db => { if (db.Frames.RemoveAll(f => f.Id == id) == 0) throw new ApiException(404, "Frame not found."); return true; });
    latest.Forget(id);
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
app.MapGet("/api/admin/library/managed",async(string? sourceId,CancellationToken ct)=>{
    using var account=sources.Acquire(sourceId);var photos=await account.Library.ManagedPhotos(ct);sources.EnsureCurrent(account.Source);return Results.Ok(photos);
});
app.MapGet("/api/admin/library/photos", async (string albumId, string? sourceId, CancellationToken ct) =>
{
    using var account = sources.Acquire(sourceId); var photos = await account.Library.AlbumPhotos(Security.Id(albumId), ct); sources.EnsureCurrent(account.Source); return Results.Ok(photos);
});
app.MapGet("/api/admin/library/photos/{id}/thumbnail", async (string id, string? sourceId, CancellationToken ct) =>
{
    using var account = sources.Acquire(sourceId); var media = await account.Library.Preview(Security.Id(id), ct); sources.EnsureCurrent(account.Source); return Results.File(media.Bytes, media.ContentType);
});

app.MapGet("/api/admin/policy",()=>Results.Ok(store.Snapshot().Policy));
app.MapPut("/api/admin/policy",(ManagerPolicy policy)=>{
    policy.Validate();lock(releaseGate){var removed=store.Change(db=>{db.Policy=policy;return ManagerPolicy.Prune(db);});
        foreach(var release in removed){string file=Path.Combine(store.ReleaseDirectory,release.Id+".apk");try{File.Delete(file);}catch(IOException){}}}
    return Results.Ok(policy);
});
app.MapGet("/api/admin/releases", () => Results.Ok(store.Snapshot().Releases.OrderByDescending(r => r.VersionCode)));
app.MapGet("/api/admin/releases/{id}/download", (string id) =>
{
    id = Security.Id(id);
    var release = store.Snapshot().Releases.FirstOrDefault(r => r.Id == id) ?? throw new ApiException(404, "Release not found.");
    string path = Path.Combine(store.ReleaseDirectory, id + ".apk");
    if (!File.Exists(path)) throw new ApiException(404, "Release file is unavailable.");
    lock(releaseGate){if(!File.Exists(path))throw new ApiException(404,"Release was retired; refresh the list.");return Results.File(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete), "application/vnd.android.package-archive", fileDownloadName: $"Family-Frame-build-{release.VersionCode}.apk", enableRangeProcessing: false);}
});
app.MapPost("/api/admin/releases", async (int versionCode, string versionName, HttpContext context, ReleaseCatalog catalog) =>
{
    byte[] bytes = await ImmichLibrary.ReadBounded(context.Request.Body, ReleaseCatalog.MaxBytes, context.RequestAborted);
    var release = await catalog.Add(bytes,versionCode,versionName,context.RequestAborted);
    return Results.Created("/api/admin/releases", release);
});
app.MapPost("/api/admin/releases/{id}/approve",(string id,ReleaseCatalog catalog)=>Results.Ok(catalog.Approve(Security.Id(id))));
app.MapGet("/api/admin/release-source",(GitHubReleaseMirror mirror)=>Results.Ok(new{settings=store.Snapshot().ReleaseSource,status=mirror.Status}));
app.MapPut("/api/admin/release-source",(GitHubReleaseSettings settings)=>{settings.Validate();lock(releaseGate)store.Change(db=>{db.ReleaseSource=settings;return true;});return Results.Ok(settings);});
app.MapPost("/api/admin/release-source/check",async(GitHubReleaseMirror mirror,CancellationToken ct)=>Results.Ok(await mirror.Check(ct,true)));

app.MapGet("/api/frame/manifest", async (int? protocol, string? online, string? secondary, HttpContext context) =>
{
    var frame = Current(context, store);
    using var account = sources.AcquireFrame(frame);
    frame = account.Frame;
    var assigned = await CachePolicy.Eligible(frame, account.Library, context.RequestAborted);
    var modern=protocol is >=2;
    var top = latest.Observe(frame, account.Source.CollectionId, assigned, () =>
    {
        account.EnsureCurrent();
        Unchanged(context, store, frame);
    });
    // Clients without static playback support rotate the primary cache.
    // Never include Latest Only exceptions in those older manifests.
    if (protocol is not >= 3 || frame.Heartbeat?.VersionCode is > 0 and < 47)
        top = top.Where(p => assigned.NormallyShared(p.Id)).ToArray();
    var photos = LatestPlayback.Prioritize(assigned.Select(frame, account.Source.CollectionId, legacyDaySelection: !modern),
        top, frame.Settings.MaxCachePhotos);
    var dayPhotos = modern ? assigned.TodayBuffer(frame,account.Source.CollectionId,photos) : Array.Empty<Photo>();
    var playable = protocol is >= 3
        ? frame.Settings.Order == "latest" ? top.Take(1).ToArray() : assigned.Playable(frame, account.Source.CollectionId)
        : Array.Empty<Photo>();
    var retainedIds=OnlinePlayback.RetainedIds(online);
    var secondaryIds=OnlinePlayback.SecondaryIds(secondary);
    var secondaryAssigned=assigned;
    if(secondaryIds.Length>0&&frame.DisabledSourceIds.Length>0)
    {
        using var retention=sources.AcquireFrame(frame,includeDisabled:true);
        secondaryAssigned=await CachePolicy.Eligible(retention.Frame,retention.Library,context.RequestAborted);
        retention.EnsureCurrent();
    }
    var playback=protocol is >=3?new {latestId=top.FirstOrDefault()?.Id,latestPreviousId=top.ElementAtOrDefault(1)?.Id,latestAlbum=frame.Settings.LatestAlbum,scope=OnlinePlayback.Scope(frame,account.Source.CollectionId),total=playable.Length,today=playable.Count(photo=>OnlinePlayback.Today(photo,frame)),dateKey=OnlinePlayback.DateKey(frame),sequenceRevision=frame.Settings.Order=="today"?OnlinePlayback.SequenceRevision(playable):null,checkedIds=retainedIds,retained=playable.Where(photo=>retainedIds.Contains(photo.Id)).Select(photo=>DevicePhoto(photo,account,focusService,-1)).ToArray(),secondaryCheckedIds=secondaryIds,secondaryRetained=secondaryAssigned.Retainable(frame,account.Source.CollectionId).Where(photo=>secondaryIds.Contains(photo.Id)).Select(photo=>new {photo.Id,photo.MediaRevision,photo.AlbumName,photo.TakenAt,sourceId=photo.SourceId??frame.SourceId,sourceName=photo.SourceName??account.Source.Name}).ToArray()}:null;
    var hiddenState = HiddenPolicy.State(frame, account.Source.CollectionId, assigned);
    frame = Unchanged(context, store, frame);
    var release = ReleaseCatalog.Offer(store.Snapshot(),frame);
    var update = release is null ? null : new { release.Id, release.VersionCode, release.VersionName, release.Sha256, release.SizeBytes, downloadUrl = "/api/frame/releases/" + release.Id + "/apk" };
    var outputPhotos = photos.Select((p, priority) => new { p.Id, p.AlbumName, p.TakenAt, p.Description, p.MediaRevision, sourceId = p.SourceId ?? frame.SourceId, sourceName = p.SourceName ?? account.Source.Name,
        focusRegion = account.Focus(focusService, p), cachePriority = priority,
        imageUrl = "/api/frame/photos/" + p.Id + "?collectionId=" + account.Source.CollectionId + (p.MediaRevision is null ? "" : "&mediaRevision=" + p.MediaRevision) }).ToArray();
    var dayOutput=dayPhotos.Select((p,index)=>new {p.Id,p.AlbumName,p.TakenAt,p.Description,p.MediaRevision,sourceId=p.SourceId??frame.SourceId,sourceName=p.SourceName??account.Source.Name,focusRegion=account.Focus(focusService,p),cachePriority=1000+index,imageUrl="/api/frame/photos/"+p.Id+"?collectionId="+account.Source.CollectionId+(p.MediaRevision is null?"":"&mediaRevision="+p.MediaRevision)}).ToArray();
    account.EnsureCurrent();
    Unchanged(context, store, frame);
    string revision = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { frame.ConfigVersion, account.Source.CollectionId, photos = outputPhotos, latestId = top.FirstOrDefault()?.Id, onThisDay=dayOutput, hiddenState, frame.Settings, update }, Security.Json))).ToLowerInvariant();
    return Results.Ok(new { protocolVersion = protocol is >=3?3:2, frameId = frame.Id, collectionId = account.Source.CollectionId, frame.Name, frame.ConfigVersion, revision, frame.Settings, photos = outputPhotos, onThisDay = new {photos=dayOutput}, playback, rotation=LibraryRotation.Describe(frame), libraries = account.Libraries(), hiddenState, update });
});
app.MapPost("/api/frame/playback",async(OnlinePlaybackRequest request,HttpContext context)=>{
    var frame=Current(context,store);using var account=sources.AcquireFrame(frame);frame=account.Frame;
    if(request.CollectionId!=account.Source.CollectionId)throw new ApiException(409,"Photo collection changed; refresh synchronization.");
    var eligible=await CachePolicy.Eligible(frame,account.Library,context.RequestAborted);var playable = frame.Settings.Order == "latest"
        ? latest.Pinned(frame, account.Source.CollectionId, eligible).Take(1).ToArray()
        : eligible.Playable(frame, account.Source.CollectionId);
    var next=OnlinePlayback.Next(playable,frame,request);account.EnsureCurrent();Unchanged(context,store,frame);
    return Results.Ok(new {scope=OnlinePlayback.Scope(frame,account.Source.CollectionId),collectionId=account.Source.CollectionId,total=playable.Length,today=playable.Count(photo=>OnlinePlayback.Today(photo,frame)),photo=next is null?null:DevicePhoto(next,account,focusService,-1),wrapped=OnlinePlayback.Wrapped(playable,frame,request,next),exhausted=next is null});
});
app.MapPost("/api/admin/frames/{id}/remote",(string id)=>{var frame=store.Frame(Security.Id(id));return Results.Ok(remote.Start(frame.Id));});
app.MapGet("/api/admin/frames/{id}/remote",(string id)=>{store.Frame(Security.Id(id));return Results.Ok(new {session=remote.Status(id)});});
app.MapDelete("/api/admin/frames/{id}/remote",(string id,string sessionId)=>{store.Frame(Security.Id(id));remote.Stop(id,sessionId);return Results.NoContent();});
app.MapPost("/api/admin/frames/{id}/remote/action",(string id,RemoteAction action)=>{store.Frame(Security.Id(id));return Results.Ok(remote.Enqueue(id,action));});
app.MapGet("/api/admin/frames/{id}/remote/image",(string id,string sessionId,string screenshotId)=>{store.Frame(Security.Id(id));return Results.File(remote.Image(id,sessionId,screenshotId),"image/png");});
app.MapGet("/api/frame/remote",(HttpContext context)=>Results.Ok(new {session=remote.Poll(Current(context,store).Id)}));
app.MapPost("/api/frame/remote/decision",(RemoteDecision decision,HttpContext context)=>{remote.Decide(Current(context,store).Id,decision);return Results.NoContent();});
app.MapPost("/api/frame/remote/ack",(RemoteAcknowledgment ack,HttpContext context)=>{remote.Ack(Current(context,store).Id,ack);return Results.NoContent();});
app.MapPost("/api/frame/remote/screen",async(string sessionId,string commandId,HttpContext context)=>{var frame=Current(context,store);byte[] png=await ImmichLibrary.ReadBounded(context.Request.Body,2*1024*1024,context.RequestAborted);remote.Capture(frame.Id,sessionId,commandId,png);return Results.NoContent();});

app.MapGet("/api/frame/settings",(HttpContext context)=>{var frame=Current(context,store);return Results.Ok(new {frameId=frame.Id,frame.ConfigVersion,frame.Settings});});
app.MapPost("/api/frame/settings",(SharedSettingsRequest request,HttpContext context)=>{
    var prior=Current(context,store);SharedSettingsResult? outcome=null;
    var updated=store.Update(prior.Id,current=>{
        if(!Security.Equal(current.TokenHash,(string)context.Items["tokenHash"]!))throw new ApiException(401,"Device authentication required.");
        outcome=SharedSettings.Apply(current,request);return outcome.Frame;
    });
    return Results.Ok(new {frameId=updated.Id,updated.ConfigVersion,updated.Settings,accepted=outcome!.Accepted,conflicted=outcome.Conflicted});
});
app.MapPost("/api/frame/day-mix",(DayMixRequest request,HttpContext context)=>{
    var frame=Current(context,store);var updated=store.Update(frame.Id,current=>{var settings=current.Settings with {OnThisDayWeightPercent=request.WeightPercent};settings.Validate();return current with {Settings=settings,ConfigVersion=current.ConfigVersion+1};});return Results.Ok(new {weightPercent=updated.Settings.OnThisDayWeightPercent});
});
app.MapPost("/api/frame/day-buffer",(DayBufferRequest request,HttpContext context)=>{
    var frame=Current(context,store);var updated=store.Update(frame.Id,current=>{var settings=current.Settings with {OnThisDayBufferPhotos=request.Photos};settings.Validate();return current with {Settings=settings,ConfigVersion=current.ConfigVersion+1};});return Results.Ok(new {photos=updated.Settings.OnThisDayBufferPhotos});
});
app.MapGet("/api/frame/update",(HttpContext context)=>{
    var frame=Current(context,store);var release=ReleaseCatalog.Offer(store.Snapshot(),frame);
    return Results.Ok(new {frameId=frame.Id,update=release is null?null:new {release.Id,release.VersionCode,release.VersionName,release.Sha256,release.SizeBytes,downloadUrl="/api/frame/releases/"+release.Id+"/apk"}});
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
    using var account = sources.AcquireFrame(frame);
    frame = account.Frame;
    if (collectionId != account.Source.CollectionId) throw new ApiException(409, "Photo collection changed; refresh the manifest.");
    var assigned = await CachePolicy.Eligible(frame, account.Library, context.RequestAborted);
    bool already = frame.CacheSkipCollectionId == collectionId && frame.CacheSkippedPhotos.Contains(photoId);
    var selected = LatestPlayback.Prioritize(assigned.Select(frame, collectionId), latest.Pinned(frame, collectionId, assigned), frame.Settings.MaxCachePhotos);
    if (!already && !selected.Any(p => p.Id == photoId)) throw new ApiException(404, "Photo is no longer in the cache selection.");
    account.EnsureCurrent();
    store.Change(db =>
    {
        int index = db.Frames.FindIndex(f => f.Id == frame.Id);
        if (index < 0) throw new ApiException(404, "Frame not found.");
        var current = db.Frames[index];
        if (current.ConfigVersion != frame.ConfigVersion || !account.IsCurrent(db)) throw new ApiException(409, "Frame changed; refresh and retry.");
        string[] skipped = current.CacheSkipCollectionId == collectionId ? current.CacheSkippedPhotos : [];
        if (skipped.Contains(photoId)) return true;
        if (skipped.Length >= 1000) skipped = skipped.TakeLast(999).ToArray();
        db.Frames[index] = current with { CacheSkipCollectionId = collectionId, CacheSkippedPhotos = [.. skipped, photoId], ConfigVersion = current.ConfigVersion + 1 };
        return true;
    });
    return Results.Ok(new { removed = true });
});
app.MapGet("/api/frame/photos/{id}", async (string id, string? collectionId, string? mediaRevision, string? playbackScope, HttpContext context) =>
{
    id = Security.Id(id);
    var frame = Current(context, store);
    using var account = sources.AcquireFrame(frame);
    frame = account.Frame;
    if (collectionId != account.Source.CollectionId) throw new ApiException(409, "Photo collection changed; refresh the manifest.");
    var eligible=await CachePolicy.Eligible(frame,account.Library,context.RequestAborted);var pinned = latest.Pinned(frame, account.Source.CollectionId, eligible);
    var selected = LatestPlayback.Prioritize(eligible.Select(frame, account.Source.CollectionId), pinned, frame.Settings.MaxCachePhotos);
    bool onlinePlayback=playbackScope is not null;
    if(onlinePlayback&&playbackScope!=OnlinePlayback.Scope(frame,account.Source.CollectionId))throw new ApiException(409,"Playback collection changed; refresh synchronization.");
    var allowed=onlinePlayback?(frame.Settings.Order=="latest"?pinned.Take(1):eligible.Playable(frame,account.Source.CollectionId)):selected.Concat(eligible.TodayBuffer(frame,account.Source.CollectionId,selected)).Concat(eligible.Select(frame,account.Source.CollectionId,legacyDaySelection:true));
    if(!allowed.Any(p=>p.Id==id))throw new ApiException(404,"Photo is not assigned to this frame.");
    var media = await account.Library.Preview(id, context.RequestAborted, mediaRevision);
    Unchanged(context, store, frame);
    return Results.File(media.Bytes, media.ContentType);
});
app.MapPost("/api/frame/hidden", async (HiddenRequest request, HttpContext context) =>
{
    if (request.Hidden is not bool desired) throw new ApiException(400, "The desired hidden state is required.");
    string collectionId = Security.Id(request.CollectionId), photoId = Security.Id(request.PhotoId);
    var frame = Current(context, store);
    using var account = sources.AcquireFrame(frame);
    frame = account.Frame;
    if (collectionId != account.Source.CollectionId) throw new ApiException(409, "Photo collection changed; refresh the manifest.");
    if (desired && !HiddenPolicy.Matches(frame, collectionId, photoId, true))
    {
        var assigned = await CachePolicy.Eligible(frame, account.Library, context.RequestAborted);
        if ((!assigned.NormallyShared(photoId) && !latest.Pinned(frame, collectionId, assigned).Any(photo => photo.Id == photoId)) ||
            await account.Library.Photo(photoId, context.RequestAborted, true) is null)
            throw new ApiException(404, "Photo is not currently available to this frame.");
    }
    var updated = store.Change(db =>
    {
        int index = db.Frames.FindIndex(item => item.Id == frame.Id);
        if (index < 0 || !Security.Equal(db.Frames[index].TokenHash, (string)context.Items["tokenHash"]!)) throw new ApiException(401, "Device authentication required.");
        var current = db.Frames[index];
        if (current.SourceId != frame.SourceId || !account.IsCurrent(db))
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
    using var account = sources.AcquireFrame(frame);
    frame = account.Frame;
    if (collectionId != account.Source.CollectionId) throw new ApiException(409, "Photo collection changed; refresh the manifest.");
    int start = offset ?? 0, count = limit ?? 6;
    if (start is < 0 or > HiddenPolicy.Limit || count is < 1 or > 12) throw new ApiException(400, "Hidden photo page is outside its supported range.");
    var assigned = await CachePolicy.Eligible(frame, account.Library, context.RequestAborted);
    account.EnsureCurrent(); Unchanged(context, store, frame);
    return Results.Ok(HiddenPolicy.Page(frame, collectionId, assigned, start, count));
});
app.MapGet("/api/frame/hidden/{id}/preview", async (string id, string? collectionId, string? mediaRevision, HttpContext context) =>
{
    id = Security.Id(id);
    var frame = Current(context, store);
    using var account = sources.AcquireFrame(frame);
    frame = account.Frame;
    if (collectionId != account.Source.CollectionId) throw new ApiException(409, "Photo collection changed; refresh the manifest.");
    if (!HiddenPolicy.Entries(frame, collectionId).ContainsKey(id)) throw new ApiException(404, "Photo is not hidden on this frame.");
    var assigned = await CachePolicy.Eligible(frame, account.Library, context.RequestAborted);
    var photo = assigned.Find(id) ?? throw new ApiException(404, "Photo is not currently available to this frame.");
    if (photo.MediaRevision is not null && mediaRevision != photo.MediaRevision) throw new ApiException(409, "Photo changed; refresh hidden photos.");
    var media = await account.Library.Preview(id, context.RequestAborted, mediaRevision);
    account.EnsureCurrent(); Unchanged(context, store, frame);
    return Results.File(media.Bytes, media.ContentType);
});
app.MapPost("/api/frame/heartbeat", (Heartbeat heartbeat, HttpContext context) =>
{
    heartbeat.Validate();
    var frame = Current(context, store);
    store.Update(frame.Id, old => { if (!Security.Equal(old.TokenHash, (string)context.Items["tokenHash"]!)) throw new ApiException(401, "Device authentication required."); return old with { Heartbeat = heartbeat with { Inventory = heartbeat.Inventory ?? old.Heartbeat?.Inventory }, LastSeen = DateTimeOffset.UtcNow }; });
    return Results.NoContent();
});
app.MapGet("/api/frame/releases/{id}/apk", (string id, HttpContext context) =>
{
    var frame = Current(context, store);
    id = Security.Id(id);
    if (ReleaseCatalog.Offer(store.Snapshot(),frame)?.Id != id) throw new ApiException(404, "Release is not assigned to this frame.");
    lock(releaseGate){string path=Path.Combine(store.ReleaseDirectory,id+".apk");if(!File.Exists(path))throw new ApiException(404,"Release is unavailable.");return Results.File(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete), "application/vnd.android.package-archive", enableRangeProcessing:false);}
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
static object DevicePhoto(Photo photo,FrameLibraryLease account,FaceFocusService focus,int priority)=>new {
    photo.Id,photo.AlbumName,photo.TakenAt,photo.Description,photo.MediaRevision,sourceId=photo.SourceId??account.Frame.SourceId,sourceName=photo.SourceName??account.Source.Name,
    focusRegion=account.Focus(focus,photo),cachePriority=priority,
    imageUrl="/api/frame/photos/"+photo.Id+"?collectionId="+account.Source.CollectionId+"&playbackScope="+OnlinePlayback.Scope(account.Frame,account.Source.CollectionId)+(photo.MediaRevision is null?"":"&mediaRevision="+photo.MediaRevision)
};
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
