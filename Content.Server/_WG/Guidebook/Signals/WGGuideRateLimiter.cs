using System.Linq;
using Robust.Shared.Network;

namespace Content.Server._WG.Guidebook.Signals;

/// <summary>A fixed allowance per player per window of time: once it is used up, more is refused until the window ends.</summary>
public sealed class WGGuideRateLimiter
{
    private readonly int _limit;
    private readonly TimeSpan _window;
    private readonly Dictionary<NetUserId, (TimeSpan Start, int Used)> _used = new();

    public WGGuideRateLimiter(int limit, TimeSpan window)
    {
        _limit = limit;
        _window = window;
    }

    /// <summary>Takes up to <paramref name="wanted"/> from the player's allowance and returns how much it got.</summary>
    public int Take(NetUserId user, TimeSpan now, int wanted = 1)
    {
        if (wanted <= 0)
            return 0;

        if (!_used.TryGetValue(user, out var used) || now >= used.Start + _window)
            used = (now, 0);

        var given = Math.Min(wanted, _limit - used.Used);
        if (given <= 0)
            return 0;

        _used[user] = (used.Start, used.Used + given);
        return given;
    }

    /// <summary>Takes one from the player's allowance; false when it is used up.</summary>
    public bool TryTake(NetUserId user, TimeSpan now)
    {
        return Take(user, now) == 1;
    }

    /// <summary>Forgets players whose window has ended.</summary>
    public void Prune(TimeSpan now)
    {
        foreach (var user in _used.Where(u => now >= u.Value.Start + _window).Select(u => u.Key).ToList())
        {
            _used.Remove(user);
        }
    }
}
