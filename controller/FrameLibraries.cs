using System.Security.Cryptography;
using System.Text;

namespace FamilyFrames;

public sealed record LibrarySelection
{
    public string SourceId { get; init; } = Source.DefaultId;
    public string[] AlbumIds { get; init; } = [];
    public string[] PhotoIds { get; init; } = [];
    public bool ManagedUploads { get; init; }
}

// Source membership is controller-owned; DisabledSourceIds is a device preference.
public static class FrameLibraries
{
    public static LibrarySelection[] Selections(Frame frame) => frame.Libraries ??
        [new LibrarySelection { SourceId = frame.SourceId, AlbumIds = frame.AlbumIds, PhotoIds = frame.PhotoIds }];
    public static bool Contains(Frame frame, string sourceId) => Selections(frame).Any(s => s.SourceId == sourceId);
    public static string[] KeepOneEnabled(IEnumerable<LibrarySelection> selections,IEnumerable<string> disabled){var ids=selections.Select(s=>s.SourceId).ToArray();var set=disabled.Where(ids.Contains).ToHashSet();if(ids.Length>0&&ids.All(set.Contains))set.Remove(ids[0]);return set.Order(StringComparer.Ordinal).ToArray();}
    public static string ScopedId(string sourceId, string id) => new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("family-frame-source-v1\0" + sourceId + "\0" + id)).AsSpan(0, 16)).ToString();
    public static string Collection(Frame frame, Database db)
    {
        if (frame.Libraries is null) return db.Sources.First(s => s.Id == frame.SourceId).CollectionId;
        string identity = string.Join(";", Selections(frame).OrderBy(s => s.SourceId, StringComparer.Ordinal)
            .Select(s => s.SourceId + ":" + (db.Sources.FirstOrDefault(source => source.Id == s.SourceId)?.CollectionId ?? throw new ApiException(409, "A frame library is unavailable."))));
        return ScopedId(frame.Id, identity);
    }
    public static string Signature(IEnumerable<LibrarySelection> selections) => string.Join(";", selections.OrderBy(s => s.SourceId, StringComparer.Ordinal)
        .Select(s => s.SourceId + ":" + s.ManagedUploads + ":" + string.Join(",", s.AlbumIds.Order()) + ":" + string.Join(",", s.PhotoIds.Order())));
}

public sealed class FrameLibraryLease : IDisposable
{
    private readonly StateStore store;
    private readonly SourceLibraries.Lease[] leases;
    public Frame Frame { get; }
    public Source Source { get; }
    public IPhotoLibrary Library { get; }
    public FrameLibraryLease(StateStore store, SourceLibraries sources, Frame frame, bool includeDisabled = false)
    {
        this.store = store;
        var acquired = new List<SourceLibraries.Lease>();
        try
        {
            foreach (var selection in FrameLibraries.Selections(frame)) acquired.Add(sources.Acquire(selection.SourceId));
            leases = acquired.ToArray();
            string collection = FrameLibraries.Collection(frame, store.Snapshot());
            Source = leases[0].Source with { CollectionId = collection };
            if (frame.Libraries is null) { Frame = frame; Library = leases[0].Library; }
            else
            {
                // The normal media/playback view excludes disabled sources. Only bounded
                // retention revalidation requests the full still-assigned metadata view.
                var enabled = frame.Libraries.Where(s => includeDisabled || !frame.DisabledSourceIds.Contains(s.SourceId)).ToArray();
                Frame = frame with
                {
                    AlbumIds = enabled.SelectMany(s => s.AlbumIds.Select(id => FrameLibraries.ScopedId(s.SourceId, id))
                        .Concat(s.ManagedUploads ? [FrameLibraries.ScopedId(s.SourceId, "managed-uploads")] : [])).ToArray(),
                    PhotoIds = enabled.SelectMany(s => s.PhotoIds.Select(id => FrameLibraries.ScopedId(s.SourceId, id))).ToArray(),
                    AlbumAssignedAt = null, PhotoAssignedAt = null
                };
                Library = new CombinedLibrary(enabled, leases, frame.Settings.Order == "latest" ? frame.Settings.LatestAlbum : "");
            }
            EnsureCurrent();
        }
        catch { foreach (var lease in acquired) lease.Dispose(); throw; }
    }
    public void EnsureCurrent()
    {
        var db = store.Snapshot();
        if (leases.Any(l => !db.Sources.Any(s => s.Id == l.Source.Id && s.CollectionId == l.Source.CollectionId)))
            throw new ApiException(409, "A source credential changed; retry synchronization.");
    }
    public bool IsCurrent(Database db) => leases.All(l => db.Sources.Any(s => s.Id == l.Source.Id && s.CollectionId == l.Source.CollectionId));
    public FocusRegion? Focus(FaceFocusService service, Photo photo)
    {
        var lease = leases.FirstOrDefault(l => l.Source.Id == (photo.SourceId ?? Frame.SourceId));
        return lease is null ? null : service.GetOrQueue(Frame, lease.Source, photo with { Id = photo.OriginalId ?? photo.Id });
    }
    public object[] Libraries() => leases.Select(l => (object)new { sourceId = l.Source.Id, name = l.Source.Name, enabled = !Frame.DisabledSourceIds.Contains(l.Source.Id), participates = FrameLibraries.Selections(Frame).Any(s=>s.SourceId==l.Source.Id&&LibraryRotation.HasSharing(s)) }).ToArray();
    public void Dispose() { foreach (var lease in leases) lease.Dispose(); }

    private sealed class CombinedLibrary : IPhotoLibrary
    {
        private readonly LibrarySelection[] selections;
        private readonly Dictionary<string, SourceLibraries.Lease> sources;
        private readonly Dictionary<string, (string Source, string Asset)> photos = [];
        private readonly Dictionary<string, (string Source, string Album)> albums = [];
        public bool Configured => sources.Values.All(s => s.Library.Configured);
        public string Mode => "combined";
        public CombinedLibrary(LibrarySelection[] selections, SourceLibraries.Lease[] leases, string latestAlbum)
        {
            this.selections = selections; sources = leases.ToDictionary(s => s.Source.Id);
            foreach (var s in selections)
            {
                // Resolve the admin's static choice without adding it to the ordinary album list.
                if (latestAlbum.StartsWith(s.SourceId + "~", StringComparison.Ordinal))
                {
                    string choice = latestAlbum[(s.SourceId.Length + 1)..];
                    albums[FrameLibraries.ScopedId(s.SourceId, choice)] = (s.SourceId, choice);
                }
                foreach (string id in s.PhotoIds) photos[FrameLibraries.ScopedId(s.SourceId, id)] = (s.SourceId, id);
                foreach (string id in s.AlbumIds) albums[FrameLibraries.ScopedId(s.SourceId, id)] = (s.SourceId, id);
                if (s.ManagedUploads) albums[FrameLibraries.ScopedId(s.SourceId, "managed-uploads")] = (s.SourceId, "managed-uploads");
            }
        }
        private Photo Map(SourceLibraries.Lease source, Photo photo)
        {
            string id = FrameLibraries.ScopedId(source.Source.Id, photo.Id);
            photos[id] = (source.Source.Id, photo.Id);
            return photo with { Id = id, SourceId = source.Source.Id, SourceName = source.Source.Name, OriginalId = photo.Id };
        }
        public Task<Album[]> Albums(CancellationToken ct) => Task.FromResult(Array.Empty<Album>());
        public async Task<Photo[]> AlbumPhotos(string id, CancellationToken ct)
        {
            if (!albums.TryGetValue(id, out var key)) return [];
            var source = sources[key.Source];
            var result = key.Album == "managed-uploads" ? await source.Library.ManagedPhotos(ct) : await source.Library.AlbumPhotos(key.Album, ct);
            return result.Select(photo => Map(source, photo)).ToArray();
        }
        public Task<HashSet<string>> ManagedAssetIds(string sourceId, CancellationToken ct)
        {
            if (!selections.Any(selection => selection.SourceId == sourceId))
                return Task.FromResult(new HashSet<string>());
            return sources[sourceId].Library.ManagedAssetIds(sourceId, ct);
        }
        public async Task<Photo?> Photo(string id, CancellationToken ct, bool fresh = false)
        {
            if (!photos.TryGetValue(id, out var key)) return null;
            var source = sources[key.Source];var photo = await source.Library.Photo(key.Asset, ct, fresh);
            return photo is null ? null : Map(source, photo);
        }
        public Task<Media> Preview(string id, CancellationToken ct) => Preview(id, ct, null);
        public Task<Media> Preview(string id, CancellationToken ct, string? revision)
        {
            if (!photos.TryGetValue(id, out var key)) throw new ApiException(404, "Photo is not available to this frame.");
            return sources[key.Source].Library.Preview(key.Asset, ct, revision);
        }
    }
}
