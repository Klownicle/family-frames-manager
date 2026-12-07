using System.Threading.Channels;

namespace FamilyFrames;

public sealed class FacePermissionException : Exception { }
public readonly record struct FocusKey(string SourceId, string CollectionId, string AssetId, string MediaRevision);

// No upstream response objects or credentials are retained here. Missing/error hints
// are cached too; an absent hint is never a reason to fail photo delivery.
public sealed class FocusCache(int capacity = 4096, int pendingCapacity = 1026)
{
    private readonly object gate = new();
    private readonly Dictionary<FocusKey, (FocusRegion? Region, DateTimeOffset Until)> entries = [];
    private readonly HashSet<FocusKey> pending = [];
    public (int Cached, int Pending) Counts { get { lock (gate) return (entries.Count, pending.Count); } }
    public bool Reserve(FocusKey key, DateTimeOffset now, out FocusRegion? region)
    {
        lock (gate)
        {
            region = null;
            if (entries.TryGetValue(key, out var entry))
            {
                if (entry.Until > now) { region = entry.Region; return false; }
                entries.Remove(key);
            }
            return pending.Count < pendingCapacity && pending.Add(key);
        }
    }
    public void Abandon(FocusKey key) { lock (gate) pending.Remove(key); }
    public void Complete(FocusKey key, FocusRegion? region, DateTimeOffset until)
    {
        lock (gate)
        {
            if (!pending.Remove(key)) return;
            if (entries.Count >= capacity) entries.Remove(entries.MinBy(item => item.Value.Until).Key);
            entries[key] = (region, until);
        }
    }
}

public sealed class FaceFocusService(StateStore store, SourceLibraries sources, ILogger<FaceFocusService>? logger = null) : BackgroundService
{
    private sealed record Work(string FrameId, long ConfigVersion, FocusKey Key);
    private readonly Channel<Work> queue = Channel.CreateBounded<Work>(new BoundedChannelOptions(1024) { FullMode = BoundedChannelFullMode.Wait, SingleWriter = false, SingleReader = false });
    private readonly FocusCache cache = new();
    private readonly object cooldownGate = new();
    private readonly Dictionary<(string Source, string Collection), DateTimeOffset> deniedUntil = [];

    // Called only for already-selected photos; never performs HTTP on the manifest path.
    public FocusRegion? GetOrQueue(Frame frame, Source source, Photo photo)
    {
        if (photo.IsEdited != false || !FocusPolicy.ValidRevision(photo.MediaRevision)) return null;
        var key = new FocusKey(source.Id, source.CollectionId, photo.Id, photo.MediaRevision!);
        if (Denied(key)) return null;
        if (cache.Reserve(key, DateTimeOffset.UtcNow, out var region) && !queue.Writer.TryWrite(new(frame.Id, frame.ConfigVersion, key))) cache.Abandon(key);
        return region;
    }
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.WhenAll(Worker(stoppingToken), Worker(stoppingToken));

    private bool Current(Work work)
    {
        var db = store.Snapshot();
        return db.Frames.Any(frame => frame.Id == work.FrameId && FrameLibraries.Contains(frame, work.Key.SourceId) && !frame.DisabledSourceIds.Contains(work.Key.SourceId) && frame.ConfigVersion == work.ConfigVersion) &&
            db.Sources.Any(source => source.Id == work.Key.SourceId && source.CollectionId == work.Key.CollectionId);
    }
    private bool Denied(FocusKey key)
    {
        lock (cooldownGate) return deniedUntil.TryGetValue((key.SourceId, key.CollectionId), out var until) && until > DateTimeOffset.UtcNow;
    }
    private void Deny(FocusKey key)
    {
        lock (cooldownGate)
        {
            foreach (var expired in deniedUntil.Where(pair => pair.Value <= DateTimeOffset.UtcNow).Select(pair => pair.Key).ToArray()) deniedUntil.Remove(expired);
            if (deniedUntil.Count >= 64) deniedUntil.Remove(deniedUntil.MinBy(pair => pair.Value).Key);
            deniedUntil[(key.SourceId, key.CollectionId)] = DateTimeOffset.UtcNow.AddMinutes(5);
        }
    }
    private async Task Worker(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var work in queue.Reader.ReadAllAsync(stoppingToken))
            {
                FocusRegion? region = null;
                bool failed = false, completed = false;
                try
                {
                    if (!Current(work) || Denied(work.Key)) continue;
                    using var lease = sources.Acquire(work.Key.SourceId);
                    if (lease.Source.CollectionId != work.Key.CollectionId) continue;
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    deadline.CancelAfter(TimeSpan.FromSeconds(15));
                    var photo = new Photo(work.Key.AssetId, null, null, null, MediaRevision: work.Key.MediaRevision, IsEdited: false);
                    region = await lease.Library.Focus(photo, deadline.Token);
                    if (!Current(work)) continue;
                    logger?.LogDebug("Optional face metadata completed: {Result}", region is null ? "no-hint" : "hint");
                    completed = true;
                }
                catch (FacePermissionException) { Deny(work.Key); failed = true; completed = true; }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception error)
                {
                    // Categories only: never log upstream messages, bodies, URLs, keys or photo/person IDs.
                    logger?.LogDebug("Optional face metadata failed: {FailureType}; HTTP category {TransportCategory}; status {Status}; inner categories {InnerCategories}",
                        error.GetType().Name, error is HttpRequestException transport ? transport.HttpRequestError.ToString() : "none",
                        error is ApiException api ? api.Status : 0, UpstreamDiagnostics.Categories(error));
                    failed = true; completed = true;
                }
                finally
                {
                    if (completed) cache.Complete(work.Key, region, DateTimeOffset.UtcNow.AddMinutes(failed ? 5 : region is null ? 10 : 60));
                    else cache.Abandon(work.Key);
                }
                // Bound bursts even against a very fast upstream. Two workers maximum.
                await Task.Delay(100, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}

public static class UpstreamDiagnostics
{
    public static string Categories(Exception error)
    {
        var categories = new List<string>();
        for (Exception? current = error; current is not null && categories.Count < 4; current = current.InnerException)
            categories.Add(current.GetType().Name + (current is System.Net.Sockets.SocketException socket ? ":" + socket.SocketErrorCode + ":" + socket.ErrorCode : ""));
        return string.Join("/", categories);
    }
}
