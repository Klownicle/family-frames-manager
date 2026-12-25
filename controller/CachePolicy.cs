namespace FamilyFrames;

/// <summary>Retention priority is independent of capture-date slideshow ordering.</summary>
public static class CachePolicy
{
    public static string NextSelectionSeed(Frame previous, string sourceId, string[] albums, string[] photos) =>
        previous.SourceId != sourceId || !previous.AlbumIds.ToHashSet(StringComparer.Ordinal).SetEquals(albums) ||
        !previous.PhotoIds.ToHashSet(StringComparer.Ordinal).SetEquals(photos) ? Security.Token() : previous.CacheSelectionSeed;

    public static Dictionary<string, DateTimeOffset> AssignmentTimes(string[] previousIds, string[] nextIds,
        IReadOnlyDictionary<string, DateTimeOffset>? previousTimes, DateTimeOffset now, bool sourceChanged)
    {
        var prior = previousIds.ToHashSet(StringComparer.Ordinal);
        var result = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (string id in nextIds)
        {
            if (sourceChanged || !prior.Contains(id)) result[id] = now;
            else if (previousTimes is not null && previousTimes.TryGetValue(id, out var time)) result[id] = time;
            // An old assignment with no recorded time keeps upload-time ordering.
        }
        return result;
    }

    public static async Task<Photo[]> Select(Frame frame, IPhotoLibrary library, CancellationToken ct, string? collectionId = null)
        => (await Eligible(frame, library, ct)).Select(frame, collectionId);

    // One enumeration serves visible retention and hidden-photo availability. Do not
    // repeat an album crawl per hidden item or let hiding consume candidate slots.
    public static async Task<AssignmentSnapshot> Eligible(Frame frame, IPhotoLibrary library, CancellationToken ct)
    {
        var selected = new Dictionary<string, Candidate>(StringComparer.Ordinal);
        var arrivals = frame.Settings.Order == "latest" ? new LatestPlayback.Input(frame) : null;
        foreach (string album in frame.AlbumIds)
        {
            DateTimeOffset? assigned = Stamp(frame.AlbumAssignedAt, album);
            var members = await library.AlbumPhotos(album, ct);
            arrivals?.Album(album, members);
            foreach (var photo in members)
            {
                if (selected.TryGetValue(photo.Id, out var current))
                    selected[photo.Id] = current with { AlbumSharedAt = Later(current.AlbumSharedAt, assigned) };
                else selected.Add(photo.Id, new(photo, false, assigned, null));
            }
        }
        foreach (string id in frame.PhotoIds)
        {
            var photo = await library.Photo(id, ct);
            if (photo is null) continue;
            arrivals?.Direct(photo);
            DateTimeOffset? assigned = Stamp(frame.PhotoAssignedAt, id);
            selected[id] = selected.TryGetValue(id, out var current)
                ? current with { Explicit = true, DirectSharedAt = assigned }
                : new(photo, true, null, assigned);
        }
        if (arrivals is not null)
            await arrivals.IncludeChoice(frame, library, selected.ContainsKey, ct);
        return new AssignmentSnapshot(selected) { Arrivals = arrivals };
    }

    public sealed class AssignmentSnapshot
    {
        internal LatestPlayback.Input? Arrivals { get; init; }
        private readonly Dictionary<string, Candidate> candidates;
        internal AssignmentSnapshot(Dictionary<string, Candidate> candidates) { this.candidates = candidates; }
        internal bool NormallyShared(string id) => candidates.ContainsKey(id);
        public Photo? Find(string id) => candidates.TryGetValue(id, out var candidate) ? candidate.Photo : Arrivals?.Find(id);
        public Photo[] Retainable(Frame frame,string collectionId)
        {
            var hidden=HiddenPolicy.Entries(frame,collectionId);
            var skipped=frame.CacheSkipCollectionId==collectionId?frame.CacheSkippedPhotos.ToHashSet(StringComparer.Ordinal):[];
            return candidates.Values.Select(candidate=>candidate.Photo).Where(photo=>!hidden.ContainsKey(photo.Id)&&!skipped.Contains(photo.Id)).ToArray();
        }
        public Photo[] Playable(Frame frame,string collectionId,DateTimeOffset? now=null)
        {
            var hidden=HiddenPolicy.Entries(frame,collectionId);var rotation=LibraryRotation.Describe(frame,now);
            var skipped=frame.CacheSkipCollectionId==collectionId?frame.CacheSkippedPhotos.ToHashSet(StringComparer.Ordinal):[];
            return candidates.Values.Select(candidate=>candidate.Photo).Where(photo=>!hidden.ContainsKey(photo.Id)&&!skipped.Contains(photo.Id)&&LibraryRotation.AllowsSelected(photo,frame,rotation)&&(frame.Settings.Order!="today"||OnlinePlayback.CurrentDay(photo,frame,now))).ToArray();
        }
        public Photo[] TodayBuffer(Frame frame,string collectionId,Photo[] main,DateTimeOffset? now=null)
        {
            if(frame.Settings.Order!="on-this-day"||frame.Settings.OnThisDayBufferPhotos==0||frame.Settings.OnThisDayWeightPercent==0)return [];
            var instant=now??DateTimeOffset.UtcNow;var rotation=LibraryRotation.Describe(frame,instant);var today=TimeZoneInfo.ConvertTime(instant,TimeZoneInfo.FindSystemTimeZoneById(frame.Settings.Timezone));
            var hidden=HiddenPolicy.Entries(frame,collectionId);var skipped=frame.CacheSkipCollectionId==collectionId?frame.CacheSkippedPhotos.ToHashSet():[];var retained=main.Select(p=>p.Id).ToHashSet();
            var matching=candidates.Values.Select(c=>c.Photo).Where(p=>p.TakenAt is DateTimeOffset taken&&taken.Month==today.Month&&taken.Day==today.Day&&LibraryRotation.AllowsSelected(p,frame,rotation)&&!hidden.ContainsKey(p.Id)&&!skipped.Contains(p.Id)&&!retained.Contains(p.Id))
                .OrderBy(p=>Security.Hash((frame.CacheSelectionSeed??"")+collectionId+p.Id),StringComparer.Ordinal).ToArray();
            if(matching.Length==0)return [];
            int start=(int)((instant.ToUnixTimeSeconds()/300*frame.Settings.OnThisDayBufferPhotos)%matching.Length);
            return Enumerable.Range(0,Math.Min(frame.Settings.OnThisDayBufferPhotos,matching.Length)).Select(i=>matching[(start+i)%matching.Length]).ToArray();
        }
        public Photo[] Select(Frame frame, string? collectionId, DateTimeOffset? now = null, bool legacyDaySelection = false)
        {
            var hidden = HiddenPolicy.Entries(frame, collectionId);
            var skipped = frame.CacheSkipCollectionId == collectionId ? frame.CacheSkippedPhotos.ToHashSet(StringComparer.Ordinal) : [];
            string seed = string.IsNullOrEmpty(frame.CacheSelectionSeed) ? "legacy:" + frame.Id : frame.CacheSelectionSeed;
            var pool = candidates.Values.Where(candidate => !hidden.ContainsKey(candidate.Photo.Id) && !skipped.Contains(candidate.Photo.Id)).ToArray();
            if (legacyDaySelection && frame.Settings.Order == "on-this-day")
            {
                var today = TimeZoneInfo.ConvertTime(now ?? DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(frame.Settings.Timezone));
                var matching = pool.Where(candidate => candidate.Photo.TakenAt is DateTimeOffset taken && taken.Month == today.Month && taken.Day == today.Day).ToArray();
                if (matching.Length > 0) pool = matching;
            }
            // Stable random sampling without replacement: polling does not reshuffle.
            // Only assignment changes rotate the seed; direct shares have equal weight.
            return pool
            .OrderBy(candidate => Security.Hash(seed + "\0" + collectionId + "\0" + candidate.Photo.Id), StringComparer.Ordinal)
            .ThenBy(candidate => candidate.Photo.Id, StringComparer.Ordinal)
            .Take(frame.Settings.MaxCachePhotos).Select(candidate => candidate.Photo).ToArray();
        }
    }

    private static DateTimeOffset? Stamp(IReadOnlyDictionary<string, DateTimeOffset>? times, string id) =>
        times is not null && times.TryGetValue(id, out var value) ? value : null;
    private static DateTimeOffset? Later(DateTimeOffset? left, DateTimeOffset? right) =>
        left is null ? right : right is null || left >= right ? left : right;
    internal sealed record Candidate(Photo Photo, bool Explicit, DateTimeOffset? AlbumSharedAt, DateTimeOffset? DirectSharedAt);
}
