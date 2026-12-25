using System.Text.Json;

namespace FamilyFrames;

/// <summary>Keep only current memberships. An older upload can arrive in a watched album today.</summary>
public sealed class LatestPlayback(string directory)
{
    private readonly object gate = new();
    private readonly Dictionary<string, Snapshot> active = [];

    public static bool Assigned(Frame frame, string choice) =>
        choice == "" || FrameLibraries.Selections(frame).Any(selection =>
            selection.AlbumIds.Any(id => choice == selection.SourceId + "~" + id) ||
            choice == selection.SourceId + "~managed-uploads");

    public sealed class Input
    {
        private readonly string? target;
        private readonly string? partialCameraSource;
        internal Dictionary<string, Photo[]> Albums { get; } = [];
        internal List<Photo> Singles { get; } = [];
        public Input(Frame frame)
        {
            string choice = frame.Settings.LatestAlbum;
            if (choice.Length == 0) return;
            if (!Assigned(frame, choice)) { target = ""; return; }
            var parts = choice.Split('~');
            target = frame.Libraries is null ? parts[1] : FrameLibraries.ScopedId(parts[0], parts[1]);
            if (parts[1] == "managed-uploads" && !frame.DisabledSourceIds.Contains(parts[0]) &&
                !FrameLibraries.Selections(frame).Any(s => s.SourceId == parts[0] && s.ManagedUploads))
                partialCameraSource = parts[0];
        }

        // A virtual collection is a filter on existing access, never a grant.
        // Match original IDs only within the correct source and keep the scoped device IDs.
        internal async Task IncludeSharedUploads(Frame frame, IPhotoLibrary library,
            IEnumerable<Photo> assigned, CancellationToken ct)
        {
            if (partialCameraSource is null || target is null) return;
            var shared = assigned.Where(p => (p.SourceId ?? frame.SourceId) == partialCameraSource).ToArray();
            if (shared.Length == 0) return;
            var ids = await library.ManagedAssetIds(partialCameraSource, ct);
            Albums[target] = shared.Where(p => ids.Contains(p.OriginalId ?? p.Id))
                .Select(p => p with { AlbumName = "Camera uploads" }).ToArray();
        }

        public void Album(string id, Photo[] members)
        {
            if (target is null || id == target) Albums[id] = members;
        }

        public void Direct(Photo photo)
        {
            if (target is null) Singles.Add(photo);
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
            var eligible = assigned.Retainable(frame, collection).Select(p => p.Id).ToHashSet();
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
            var eligible = assigned.Retainable(frame, collection).Select(p => p.Id).ToHashSet();
            var allowed = input.Albums.Values.SelectMany(group => group).Concat(input.Singles)
                .Where(p => prior.Top.Contains(p.Id) && eligible.Contains(p.Id) && !frame.DisabledSourceIds.Contains(p.SourceId ?? frame.SourceId)).DistinctBy(p => p.Id).ToDictionary(p => p.Id);
            return prior.Top.Where(allowed.ContainsKey).Select(id => allowed[id]).ToArray();
        }
    }

    public static Photo[] Prioritize(Photo[] cache, Photo[] top, int capacity) =>
        top.Length == 0 ? cache : top.Concat(cache).DistinctBy(photo => photo.Id).Take(capacity).ToArray();
}
