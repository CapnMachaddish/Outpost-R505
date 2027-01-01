using System.Linq;
using Robust.Shared.Network;

namespace Content.Server._WG.JoinQueue;

/// <summary>How long each player in the lobby has been inactive, and who is next to make room for the join queue.</summary>
public sealed class LobbyIdleList
{
    private readonly Dictionary<NetUserId, Entry> _entries = new();

    /// <summary>Starts the clock of a player who is in the lobby. Keeps it running if it already is.</summary>
    public void Enter(NetUserId user, TimeSpan now)
    {
        _entries.TryAdd(user, new Entry(now));
    }

    /// <summary>Forgets a player who left the lobby.</summary>
    public void Leave(NetUserId user)
    {
        _entries.Remove(user);
    }

    /// <summary>Restarts the clock of a player who did something.</summary>
    public void Active(NetUserId user, TimeSpan now)
    {
        if (!_entries.TryGetValue(user, out var entry))
            return;

        entry.LastActive = now;
        entry.WarnedAt = null;
    }

    /// <summary>How long the player has been inactive in the lobby; null if they aren't there.</summary>
    public TimeSpan? IdleFor(NetUserId user, TimeSpan now)
    {
        return _entries.TryGetValue(user, out var entry) ? now - entry.LastActive : null;
    }

    /// <summary>
    /// Picks the players to warn and to remove so that <paramref name="needed"/> slots open, the longest idle first.
    /// Nobody is removed before they have been idle for <paramref name="limit"/> and warned for <paramref name="notice"/>.
    /// </summary>
    public (List<NetUserId> Warn, List<NetUserId> Remove) Review(TimeSpan now, TimeSpan limit, TimeSpan notice, int needed)
    {
        var warn = new List<NetUserId>();
        var remove = new List<NetUserId>();
        var due = _entries
            .Where(pair => now - pair.Value.LastActive >= limit - notice)
            .OrderBy(pair => pair.Value.LastActive)
            .Take(needed)
            .Select(pair => pair.Key)
            .ToHashSet();

        foreach (var (user, entry) in _entries)
        {
            // No longer needed: a warning from an earlier queue doesn't count for the next one.
            if (!due.Contains(user))
                entry.WarnedAt = null;
            else if (entry.WarnedAt is not { } warned)
            {
                entry.WarnedAt = now;
                warn.Add(user);
            }
            else if (now - warned >= notice && now - entry.LastActive >= limit)
                remove.Add(user);
        }

        return (warn, remove);
    }

    private sealed class Entry(TimeSpan now)
    {
        public TimeSpan LastActive = now;
        public TimeSpan? WarnedAt;
    }
}
