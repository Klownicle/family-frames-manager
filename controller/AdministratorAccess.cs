namespace FamilyFrames;

// Random access keys, not human-password storage. The bootstrap key stops being
// accepted as soon as a durable override exists; corrupt overrides fail closed.
public sealed class AdministratorAccess
{
    public sealed record Session(string TokenHash, long Generation);
    private readonly StateStore store;
    private readonly string? bootstrapHash;

    public AdministratorAccess(StateStore store, string bootstrapToken)
    {
        this.store = store;
        if (store.Administrator() is { } saved) Validate(saved);
        else
        {
            // Preserve existing bootstrap configuration compatibility. Replacement
            // input below is additionally restricted to portable HTTP-header bytes.
            if (bootstrapToken.Length is < 32 or > 512 || bootstrapToken.Any(char.IsWhiteSpace))
                throw new InvalidOperationException("Set Frame:AdminToken to a random secret of at least 32 characters.");
            bootstrapHash = Security.Hash(bootstrapToken);
        }
    }

    public Session Authenticate(string token)
    {
        var current = Effective(store.Administrator());
        if (!Security.Equal(Security.Hash(token), current.TokenHash)) throw new ApiException(401, "Administrator authentication required.");
        return current;
    }

    public long Replace(Session session, ReplaceAdministratorKey request)
    {
        if (request.CurrentToken is null || request.CurrentToken.Length > 512)
            throw new ApiException(400, "Re-enter your current administrator access key.");
        if (request.NewToken is null || request.NewToken.Length is < 32 or > 512 || request.NewToken.Any(c => c is < '!' or > '~'))
            throw new ApiException(400, "The new access key must contain 32–512 printable ASCII letters, numbers or symbols, without spaces.");
        string currentHash = Security.Hash(request.CurrentToken), nextHash = Security.Hash(request.NewToken);
        return store.Change(db =>
        {
            var current = Effective(db.Administrator);
            if (session.Generation != current.Generation || !Security.Equal(session.TokenHash, current.TokenHash))
                throw new ApiException(401, "Administrator authentication changed. Sign in again.");
            if (!Security.Equal(currentHash, current.TokenHash))
                throw new ApiException(403, "The current administrator access key was not accepted.");
            if (Security.Equal(nextHash, current.TokenHash))
                throw new ApiException(400, "Choose a different new administrator access key.");
            if (current.Generation == long.MaxValue) throw new ApiException(409, "Administrator access needs owner recovery.");
            long generation = current.Generation + 1;
            db.Administrator = new(nextHash, generation, DateTimeOffset.UtcNow);
            return generation;
        });
    }

    private Session Effective(AdministratorCredential? saved)
    {
        if (saved is not null) { Validate(saved); return new(saved.TokenHash, saved.Generation); }
        if (bootstrapHash is null) throw new InvalidDataException("Administrator access state is unavailable.");
        return new(bootstrapHash, 0);
    }
    private static void Validate(AdministratorCredential saved)
    {
        if (saved.TokenHash is null || saved.TokenHash.Length != 64 || saved.TokenHash.Any(c => c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')) || saved.Generation < 1)
            throw new InvalidDataException("Administrator access state is invalid; use offline owner recovery.");
    }
}
