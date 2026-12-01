namespace Content.Server._WG.ShiftEnd;

/// <summary>
/// Numbers reads that finish out of order, so only the newest one started for a key is kept. Tokens come from a counter
/// that is never reset, so a read started before <see cref="Clear"/> can't pass for one started after it.
/// </summary>
public sealed class WGLatestReads<TKey> where TKey : notnull
{
    private readonly Dictionary<TKey, long> _latest = new();
    private long _next;

    /// <summary>Starts a read for a key and returns its token.</summary>
    public long Start(TKey key)
    {
        var token = ++_next;
        _latest[key] = token;
        return token;
    }

    /// <summary>Whether a finished read is still the newest one started for its key.</summary>
    public bool IsLatest(TKey key, long token)
    {
        return _latest.TryGetValue(key, out var latest) && latest == token;
    }

    /// <summary>Forgets every read; any still in flight is then stale.</summary>
    public void Clear()
    {
        _latest.Clear();
    }
}
