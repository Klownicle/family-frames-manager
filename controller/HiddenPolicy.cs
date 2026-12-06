namespace FamilyFrames;

public static class HiddenPolicy
{
    public const int Limit = 1000;
    private static readonly IReadOnlyDictionary<string, DateTimeOffset> Empty = new Dictionary<string, DateTimeOffset>();
    public static IReadOnlyDictionary<string, DateTimeOffset> Entries(Frame frame, string? collectionId) =>
        collectionId is not null && frame.HiddenCollectionId == collectionId && frame.HiddenPhotos is not null ? frame.HiddenPhotos : Empty;
    public static IEnumerable<string> Ordered(Frame frame, string collectionId) => Entries(frame, collectionId)
        .OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Key);
    public static long Next(long current) => current is >= 0 and < long.MaxValue ? current + 1 : throw new ApiException(409, "Hidden photo version is unavailable.");
    public static Frame Reset(Frame frame, string collectionId) => frame with
    {
        HiddenCollectionId = collectionId, HiddenPhotos = null, HiddenVersion = Next(frame.HiddenVersion)
    };
    public static bool Matches(Frame frame, string collectionId, string photoId, bool hidden) => Entries(frame, collectionId).ContainsKey(photoId) == hidden;
    public static Frame Set(Frame frame, string collectionId, string photoId, bool hidden, DateTimeOffset now)
    {
        if (Matches(frame, collectionId, photoId, hidden)) return frame;
        var entries = new Dictionary<string, DateTimeOffset>(Entries(frame, collectionId), StringComparer.Ordinal);
        if (hidden)
        {
            if (entries.Count >= Limit) throw new ApiException(422, "Hidden photo limit reached; restore a photo first.");
            entries.Add(photoId, now);
        }
        else entries.Remove(photoId);
        return frame with { HiddenCollectionId = collectionId, HiddenPhotos = entries, HiddenVersion = Next(frame.HiddenVersion), ConfigVersion = frame.ConfigVersion + 1 };
    }
    public static object State(Frame frame, string collectionId, CachePolicy.AssignmentSnapshot assigned) => new
    {
        version = frame.HiddenVersion,
        entries = Ordered(frame, collectionId).Select(id => new { id, available = assigned.Find(id) is not null }).ToArray()
    };
    public static string PreviewUrl(string id, string collectionId, string? revision) => "/api/frame/hidden/" + id + "/preview?collectionId=" + collectionId +
        (revision is null ? "" : "&mediaRevision=" + revision);
    public static object Page(Frame frame, string collectionId, CachePolicy.AssignmentSnapshot assigned, int offset, int limit)
    {
        if (offset is < 0 or > Limit || limit is < 1 or > 12) throw new ApiException(400, "Hidden photo page is outside its supported range.");
        var items = Ordered(frame, collectionId).Skip(offset).Take(limit).Select(id =>
        {
            var photo = assigned.Find(id);
            if (photo is null) return (object)new { id, available = false };
            return new { id, available = true, photo.AlbumName, photo.TakenAt, photo.MediaRevision, previewUrl = PreviewUrl(id, collectionId, photo.MediaRevision) };
        }).ToArray();
        return new { collectionId, hiddenVersion = frame.HiddenVersion, total = Entries(frame, collectionId).Count, items };
    }
}
