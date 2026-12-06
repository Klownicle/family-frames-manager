using FamilyFrames;
using System.Text.Json;

int checks = 0;
void Check(bool yes, string description) { checks++; if (!yes) throw new Exception(description); }
void Denied(Action action, int status)
{
    try { action(); throw new Exception("Rejected access operation succeeded"); }
    catch (ApiException error) { Check(error.Status == status, "Expected safe HTTP error category"); }
}
string parent = Path.GetFullPath(Path.Combine("local", "controller-tests"));
Directory.CreateDirectory(parent);
string root = Path.Combine(parent, "administrator-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    string first = Security.Token(), second = Security.Token(), third = Security.Token();
    var store = new StateStore(Path.Combine(root, "normal"));
    store.Change(db => { db.Frames.Add(new Frame { Name = "Synthetic", TokenHash = Security.Hash("synthetic-device") }); return true; });
    string unrelated = JsonSerializer.Serialize(new { store.Snapshot().Frames, store.Snapshot().Sources }, Security.Json);
    var access = new AdministratorAccess(store, first);
    var session = access.Authenticate(first);
    Check(session.Generation == 0 && store.Administrator() is null, "Legacy state uses configured bootstrap without persisting its plaintext");
    Denied(() => access.Authenticate(second), 401);
    Denied(() => access.Replace(session, new(second, third)), 403);
    Check(access.Authenticate(first).Generation == 0, "Wrong re-entry does not revoke the valid browser session");
    foreach (string? invalid in new[] { null, "", new string('a', 31), new string('a', 513), new string('a', 31) + " ", new string('a', 31) + "\n", new string('a', 31) + "\0", new string('a', 31) + "é", new string('a', 31) + "😀" })
        Denied(() => access.Replace(session, new(first, invalid)), 400);
    Denied(() => access.Replace(session, new(null, second)), 400);
    Denied(() => access.Replace(session, new(first, first)), 400);
    Check(store.Administrator() is null, "Invalid replacement cannot create an override");
    Check(access.Replace(session, new(first, second)) == 1, "Valid replacement advances the durable generation");
    Denied(() => access.Authenticate(first), 401);
    Check(access.Authenticate(second).Generation == 1, "New access key immediately authenticates");
    Denied(() => access.Replace(session, new(first, third)), 401);
    string json = File.ReadAllText(Path.Combine(root, "normal", "state.json"));
    Check(!json.Contains(first) && !json.Contains(second) && json.Contains(Security.Hash(second)), "Only the replacement hash is persisted");
    Check(JsonSerializer.Serialize(new { store.Snapshot().Frames, store.Snapshot().Sources }, Security.Json) == unrelated, "Device credentials, source records and assignments are untouched");
    var restarted = new AdministratorAccess(new StateStore(Path.Combine(root, "normal")), first);
    Denied(() => restarted.Authenticate(first), 401);
    Check(restarted.Authenticate(second).Generation == 1, "Restart cannot reactivate the old environment key");
    Check(new AdministratorAccess(new StateStore(Path.Combine(root, "normal")), "").Authenticate(second).Generation == 1, "Persisted override does not depend on bootstrap configuration remaining present");

    var concurrentSession = access.Authenticate(second);
    string a = Security.Token(), b = Security.Token();
    int successes = 0, failures = 0;
    Parallel.Invoke(() => Rotate(a), () => Rotate(b));
    void Rotate(string next)
    {
        try { access.Replace(concurrentSession, new(second, next)); Interlocked.Increment(ref successes); }
        catch (ApiException failure) when (failure.Status == 401) { Interlocked.Increment(ref failures); }
    }
    Check(successes == 1 && failures == 1 && store.Administrator()!.Generation == 2, "Concurrent rotations using one old session commit exactly once");
    Denied(() => access.Authenticate(second), 401);
    string winner = Security.Equal(store.Administrator()!.TokenHash, Security.Hash(a)) ? a : b;
    Check(access.Authenticate(winner).Generation == 2, "Concurrent winner remains usable");
    store.Change(db => { db.Administrator = new(Security.Hash(winner), long.MaxValue, DateTimeOffset.UtcNow); return true; });
    Denied(() => access.Replace(access.Authenticate(winner), new(winner, third)), 409);
    Check(access.Authenticate(winner).Generation == long.MaxValue, "Generation exhaustion never wraps or revokes current key");

    var failedStore = new StateStore(Path.Combine(root, "write-failure"));
    var failedAccess = new AdministratorAccess(failedStore, first);
    Directory.CreateDirectory(Path.Combine(root, "write-failure", "state.json"));
    bool failedWrite = false;
    try { failedAccess.Replace(failedAccess.Authenticate(first), new(first, second)); }
    catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { failedWrite = true; }
    Check(failedWrite && failedStore.Administrator() is null, "Failed state replacement does not activate an unpersisted key");
    Check(failedAccess.Authenticate(first).Generation == 0, "Old key remains valid after failed durable write");
    Denied(() => failedAccess.Authenticate(second), 401);

    foreach (var damaged in new[] { new AdministratorCredential("bad", 1, DateTimeOffset.UtcNow), new AdministratorCredential(Security.Hash(first), 0, DateTimeOffset.UtcNow) })
    {
        store.Change(db => { db.Administrator = damaged; return true; });
        bool rejected = false;
        try { _ = new AdministratorAccess(new StateStore(Path.Combine(root, "normal")), first); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Malformed override must not fall back to the old bootstrap key");
    }
    Console.WriteLine($"Passed {checks} administrator replacement, persistence, race and write-failure assertions. No network/device calls.");
}
finally
{
    string resolved = Path.GetFullPath(root);
    if (Path.GetDirectoryName(resolved) != parent || !Path.GetFileName(resolved).StartsWith("administrator-", StringComparison.Ordinal)) throw new Exception("Unsafe test cleanup target");
    Directory.Delete(resolved, true);
}
