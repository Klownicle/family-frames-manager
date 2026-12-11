namespace FamilyFrames;

// Each credential generation owns its own HTTP client and metadata caches. Leases keep
// in-flight reads alive during rotation; the caller still rejects stale configuration.
public sealed class SourceLibraries : IDisposable
{
    private readonly StateStore store;
    private readonly IConfiguration config;
    private readonly bool fixtures;
    private readonly object gate = new();
    private readonly Dictionary<string, Entry> entries = [];
    private readonly string defaultKey;
    private readonly Func<string, IPhotoLibrary>? libraryFactory;
    private sealed class Entry(IPhotoLibrary library)
    {
        public IPhotoLibrary Library { get; } = library;
        public int Readers;
        public bool Retired;
    }

    public SourceLibraries(StateStore store, IConfiguration config, bool fixtures, Func<string, IPhotoLibrary>? libraryFactory = null)
    {
        this.store = store; this.config = config; this.fixtures = fixtures;
        this.libraryFactory = libraryFactory;
        defaultKey = config["Frame:ImmichApiKey"] ?? "";
        string fingerprint = Security.Hash(defaultKey);
        // Persist migration/default metadata even before any frame edits. A changed
        // environment key changes the opaque collection identifier on the next start.
        store.Change(db =>
        {
            int index = db.Sources.FindIndex(s => s.Id == Source.DefaultId);
            var source = db.Sources[index];
            if (source.ApiKey is null && source.DefaultKeyFingerprint != fingerprint)
            {
                db.Sources[index] = source with { DefaultKeyFingerprint = fingerprint, CollectionId = Guid.NewGuid().ToString(), Version = source.Version + 1, ApiKey = null };
                for (int i = 0; i < db.Frames.Count; i++)
                    if (FrameLibraries.Contains(db.Frames[i], source.Id)) db.Frames[i] = HiddenPolicy.Reset(db.Frames[i], FrameLibraries.Collection(db.Frames[i], db)) with { ConfigVersion = db.Frames[i].ConfigVersion + 1 };
            }
            return true;
        });
    }

    public FrameLibraryLease AcquireFrame(Frame frame, bool includeDisabled = false) => new(store, this, frame, includeDisabled);

    public static string Key(string? key)
    {
        if (key is null || key.Length is < 16 or > 512 || key.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) throw new ApiException(400, "An API key must contain 16–512 non-whitespace characters.");
        return key;
    }
    private IPhotoLibrary Create(string key) => libraryFactory is not null ? libraryFactory(key) : fixtures ? new FixtureLibrary() : new ImmichLibrary(config, key);
    public async Task Validate(string key, CancellationToken ct)
    {
        var candidate = Create(Key(key));
        try { await candidate.Albums(ct); }
        finally { (candidate as IDisposable)?.Dispose(); }
    }
    public Lease Acquire(string? id = null)
    {
        id = id is null ? Source.DefaultId : Security.Id(id);
        lock (gate)
        {
            var snapshot = store.Snapshot();
            PruneLocked(snapshot);
            var source = snapshot.Sources.FirstOrDefault(s => s.Id == id) ?? throw new ApiException(404, "Source account not found.");
            string cacheKey = source.Id + ":" + source.CollectionId;
            if (!entries.TryGetValue(cacheKey, out var entry)) entries[cacheKey] = entry = new Entry(Create(source.ApiKey ?? (source.Id == Source.DefaultId ? defaultKey : "")));
            entry.Readers++;
            return new Lease(source, entry.Library, () =>
            {
                lock (gate) { if (--entry.Readers == 0 && entry.Retired) (entry.Library as IDisposable)?.Dispose(); }
            });
        }
    }
    public void Prune() { lock (gate) PruneLocked(store.Snapshot()); }
    private void PruneLocked(Database snapshot)
    {
        var active = snapshot.Sources.Select(s => s.Id + ":" + s.CollectionId).ToHashSet();
        foreach (var item in entries.Where(e => !active.Contains(e.Key)).ToArray())
        {
            entries.Remove(item.Key); item.Value.Retired = true;
            if (item.Value.Readers == 0) (item.Value.Library as IDisposable)?.Dispose();
        }
    }
    public void EnsureCurrent(Source source)
    {
        if (!store.Snapshot().Sources.Any(s => s.Id == source.Id && s.CollectionId == source.CollectionId)) throw new ApiException(409, "Source account changed; retry the request.");
    }
    public void Dispose()
    {
        lock (gate)
        {
            foreach (var entry in entries.Values) { entry.Retired = true; if (entry.Readers == 0) (entry.Library as IDisposable)?.Dispose(); }
            entries.Clear();
        }
    }
    public sealed class Lease(Source source, IPhotoLibrary library, Action release) : IDisposable
    {
        public Source Source { get; } = source;
        public IPhotoLibrary Library { get; } = library;
        private Action? release = release;
        public void Dispose() => Interlocked.Exchange(ref release, null)?.Invoke();
    }
}
