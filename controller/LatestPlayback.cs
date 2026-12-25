using System.Text.Json;

namespace FamilyFrames;

/// <summary>Keep only current memberships. An older upload can arrive in a watched album today.</summary>
public sealed class LatestPlayback(string directory)
{
    private readonly object gate = new();
    private readonly Dictionary<string, Snapshot> active = [];

    public static (string SourceId, string AlbumId) Parse(string choice)
    {
        var parts = choice.Split('~');
        if (parts.Length != 2 || Security.Id(parts[0]) != parts[0] ||
            (parts[1] != "managed-uploads" && Security.Id(parts[1]) != parts[1]))
            throw new ApiException(400, "Choose an album from an attached library.");
        return (parts[0], parts[1]);
    }

    public static async Task<string> SelectionScope(LibrarySelection selection, string albumId,
        IPhotoLibrary library, CancellationToken ct)
    {
        bool camera = albumId == "managed-uploads";
        if (!camera && !(await library.Albums(ct)).Any(a => a.Id == albumId))
            throw new ApiException(400, "That album is unavailable in the chosen library.");
        if (camera ? selection.ManagedUploads : selection.AlbumIds.Contains(albumId)) return "shared";
        if (selection.PhotoIds.Length > 0)
        {
            var direct = selection.PhotoIds.ToHashSet(StringComparer.Ordinal);
            var members = camera ? await library.ManagedPhotos(ct) : await library.AlbumPhotos(albumId, ct);
            if (members.Any(p => direct.Contains(p.Id))) return "selected";
        }
        return "album";
    }

    public sealed class Input
    {
        private readonly string? target;
        private readonly string? source;
        private readonly string? album;
        private readonly Dictionary<string, Photo> extra = [];
        internal Dictionary<string, Photo[]> Albums { get; } = [];
        internal List<Photo> Singles { get; } = [];
        internal Photo? Find(string id) => extra.GetValueOrDefault(id);
        public Input(Frame frame)
        {
            string choice = frame.Settings.LatestAlbum;
            if (choice.Length == 0) return;
            (source, album) = Parse(choice);
            if (!FrameLibraries.Contains(frame, source) || frame.DisabledSourceIds.Contains(source))
            {
                target = "";
                return;
            }
            target = frame.Libraries is null ? album : FrameLibraries.ScopedId(source, album);
        }

        // Only the pinned result can pass the media endpoint. The other members never
        // enter the ordinary sample, secondary retention or any rotating playback pool.
        internal async Task IncludeChoice(Frame frame, IPhotoLibrary library, Func<string, bool> shared, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(target) || Albums.ContainsKey(target)) return;
            bool camera = album == "managed-uploads";
            if (!camera && frame.LatestAccess == "shared" && frame.PhotoIds.Length == 0) return;
            var members = camera && frame.Libraries is null
                ? await library.ManagedPhotos(ct) : await library.AlbumPhotos(target, ct);
            var direct = frame.PhotoIds.ToHashSet(StringComparer.Ordinal);
            // Direct picks narrow the chosen collection, including when the admin
            // changes a whole share to a partial share after picking the album.
            bool subset = frame.LatestAccess == "selected" || members.Any(p => direct.Contains(p.Id));
            foreach (var photo in members)
            {
                if ((photo.SourceId ?? frame.SourceId) != source) continue;
                if (subset && !direct.Contains(photo.Id)) continue;
                // Preserve legacy Camera Uploads filters without granting new access.
                if (!subset && frame.LatestAccess != "album" && !(camera && shared(photo.Id))) continue;
                extra[photo.Id] = photo;
            }
            Albums[target] = extra.Values.ToArray();
        }

        public void Album(string id, Photo[] members)
        {
            if (target is null || id == target) Albums[id] = members;
        }

        public void Direct(Photo photo)
        {
            if (target is null) Singles.Add(photo);
        }

        internal HashSet<string> EligibleIds(Frame frame, string collection, CachePolicy.AssignmentSnapshot assigned)
        {
            var eligible = assigned.Retainable(frame, collection).Select(p => p.Id).ToHashSet();
            var hidden = HiddenPolicy.Entries(frame, collection);
            var skipped = frame.CacheSkipCollectionId == collection ? frame.CacheSkippedPhotos.ToHashSet() : [];
            foreach (string id in extra.Keys)
                if (!hidden.ContainsKey(id) && !skipped.Contains(id)) eligible.Add(id);
            return eligible;
        }
    }

    // One private, atomically replaced snapshot per frame, independent of state.json and heartbeats.
    private sealed record Snapshot(string Collection, string Choice, long Batch,
        Dictionary<string, Dictionary<string, long>> Memberships, string[] Top);
    private string FileName(string id) => Path.Combine(directory, "latest-" + Security.Id(id) + ".json");

    public void Forget(string id)
    {
        lock (gate)
        {
            active.Remove(id);
            File.Delete(FileName(id));
        }
    }

    private Snapshot? Read(string frameId)
    {
        if (active.TryGetValue(frameId, out var cached)) return cached;
        string path = FileName(frameId);
        if (!File.Exists(path)) return null;
        try
        {
            var saved = JsonSerializer.Deserialize<Snapshot>(File.ReadAllBytes(path));
            if (saved is not null) active[frameId] = saved;
            return saved;
        }
        catch (JsonException) { return null; }
    }

    private void Write(string frameId, Snapshot next)
    {
        string path = FileName(frameId);
        string temporary = path + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(next));
            File.Move(temporary, path, true);
            active[frameId] = next;
        }
        finally { File.Delete(temporary); }
    }

    public Photo[] Observe(Frame frame, string collection, CachePolicy.AssignmentSnapshot assigned, Action checkCurrent)
    {
        if (assigned.Arrivals is not { } input) return [];
        lock (gate)
        {
            checkCurrent();
            var prior = Read(frame.Id);
            string choice = frame.Settings.LatestAlbum;
            if (prior?.Collection != collection || prior.Choice != choice) prior = null;
            long batch = (prior?.Batch ?? 0) + 1;
            var eligible = input.EligibleIds(frame, collection, assigned);
            var memberships = new Dictionary<string, Dictionary<string, long>>();
            var ranks = new Dictionary<string, (Photo Photo, long Batch, int Position)>();
            bool changed = prior is null;
            void Visit(string key, IEnumerable<Photo> photos)
            {
                var old = prior?.Memberships.GetValueOrDefault(key);
                var group = memberships[key] = [];
                int position = 0;
                foreach (var photo in photos)
                {
                    if (frame.DisabledSourceIds.Contains(photo.SourceId ?? frame.SourceId)) continue;
                    // First observation of a library uses Immich upload times. Only later
                    // arrivals in an already watched set outrank the initial inventory.
                    long rank = old?.GetValueOrDefault(photo.Id, batch) ?? 0;
                    group[photo.Id] = rank;
                    changed |= rank == batch;
                    if (eligible.Contains(photo.Id) && (!ranks.TryGetValue(photo.Id, out var best) || rank > best.Batch))
                        ranks[photo.Id] = (photo, rank, position);
                    position++;
                }
                changed |= old?.Count != group.Count;
            }
            foreach (var album in input.Albums) Visit(album.Key, album.Value);
            if (choice.Length == 0) Visit("direct", input.Singles);
            var winner = ranks.Values.OrderByDescending(item => item.Batch)
                .ThenByDescending(item => item.Photo.AddedAt)
                // A single import may have an identical timestamp for every photo.
                .ThenByDescending(item => item.Photo.CaptureInstant ?? item.Photo.TakenAt)
                // Match the mobile grid observed for exact ties. Immich's descending
                // search reverses these IDs, and frame-scoped IDs are unrelated hashes.
                .ThenBy(item => item.Photo.OriginalId ?? item.Photo.Id, StringComparer.Ordinal)
                .ThenBy(item => item.Position)
                .ThenBy(item => item.Photo.Id, StringComparer.Ordinal)
                .Select(item => item.Photo).FirstOrDefault();
            // Only hold a previously displayed member, never a random runner-up.
            var previous = prior?.Top.FirstOrDefault(id => id != winner?.Id && ranks.ContainsKey(id));
            Photo[] top = winner is null ? [] : previous is not null && frame.Settings.MaxCachePhotos > 1
                ? [winner, ranks[previous].Photo] : [winner];
            var ids = top.Select(photo => photo.Id).ToArray();
            if (changed || prior is null || prior.Memberships.Count != memberships.Count || !ids.SequenceEqual(prior.Top))
                Write(frame.Id, new(collection, choice, batch, memberships, ids));
            return top;
        }
    }

    // Media downloads recheck current membership even when the last poll selected this ID.
    public Photo[] Pinned(Frame frame, string collection, CachePolicy.AssignmentSnapshot assigned)
    {
        if (assigned.Arrivals is not { } input) return [];
        lock (gate)
        {
            var prior = Read(frame.Id);
            if (prior?.Collection != collection || prior.Choice != frame.Settings.LatestAlbum) return [];
            var eligible = input.EligibleIds(frame, collection, assigned);
            var allowed = input.Albums.Values.SelectMany(group => group).Concat(input.Singles)
                .Where(p => prior.Top.Contains(p.Id) && eligible.Contains(p.Id) && !frame.DisabledSourceIds.Contains(p.SourceId ?? frame.SourceId)).DistinctBy(p => p.Id).ToDictionary(p => p.Id);
            return prior.Top.Where(allowed.ContainsKey).Select(id => allowed[id]).ToArray();
        }
    }

    public static Photo[] Prioritize(Photo[] cache, Photo[] top, int capacity) =>
        top.Length == 0 ? cache : top.Concat(cache).DistinctBy(photo => photo.Id).Take(capacity).ToArray();
}
