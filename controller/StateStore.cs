using System.Text.Json;

namespace FamilyFrames;

public sealed class StateStore
{
    private readonly string path;
    private readonly object gate = new();
    private Database state;
    public string ReleaseDirectory { get; }
    public object ReleaseGate {get;}=new();

    public StateStore(string directory)
    {
        directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(directory);
        path = Path.Combine(directory, "state.json");
        ReleaseDirectory = Path.Combine(directory, "releases");
        Directory.CreateDirectory(ReleaseDirectory);
        if (File.Exists(path) && !OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        state = File.Exists(path) ? JsonSerializer.Deserialize<Database>(File.ReadAllBytes(path), Security.Json) ?? throw new InvalidDataException("Empty state database") : new();
        if (state.SchemaVersion is not (1 or 2 or 3 or 4)) throw new InvalidDataException("Unsupported controller state schema");
        if (state.SchemaVersion < 4) state = state with { SchemaVersion = 4 };
        if (!state.Sources.Any(s => s.Id == Source.DefaultId)) state.Sources.Add(new Source { Id = Source.DefaultId });
        if (state.Frames.Any(f => FrameLibraries.Selections(f).Any(selection => !state.Sources.Any(s => s.Id == selection.SourceId)))) throw new InvalidDataException("Frame references an unavailable source account");
        for(int i=0;i<state.Frames.Count;i++){var frame=state.Frames[i];var enabled=FrameLibraries.KeepOneEnabled(FrameLibraries.Selections(frame),frame.DisabledSourceIds);if(!enabled.SequenceEqual(frame.DisabledSourceIds))state.Frames[i]=frame with{DisabledSourceIds=enabled,ConfigVersion=frame.ConfigVersion+1};}
    }

    public Database Snapshot() { lock (gate) return Clone(state); }
    public AdministratorCredential? Administrator() { lock (gate) return state.Administrator; }
    public T Change<T>(Func<Database, T> action)
    {
        lock (gate)
        {
            var next = Clone(state);
            var result = action(next);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, BufferSize = 4096, Options = FileOptions.WriteThrough };
                if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using (var stream = new FileStream(temporary, options))
                {
                    JsonSerializer.Serialize(stream, next, Security.Json);
                    stream.Flush(true);
                }
                File.Move(temporary, path, true);
                state = next;
                return result;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
    public Frame Frame(string id) => Snapshot().Frames.FirstOrDefault(x => x.Id == id) ?? throw new ApiException(404, "Frame not found.");
    public Frame? Authenticate(string tokenHash) => Snapshot().Frames.FirstOrDefault(x => Security.Equal(x.TokenHash, tokenHash));
    public Frame Update(string id, Func<Frame, Frame> change) => Change(db =>
    {
        int index = db.Frames.FindIndex(x => x.Id == id);
        if (index < 0) throw new ApiException(404, "Frame not found.");
        return db.Frames[index] = change(db.Frames[index]);
    });
    private static Database Clone(Database source) => JsonSerializer.Deserialize<Database>(JsonSerializer.SerializeToUtf8Bytes(source, Security.Json), Security.Json)!;
}
