using Robust.Shared.Player;

namespace Content.Server.Afk;

public partial interface IAfkManager
{
    /// <summary>Time since the player's last input or command; null when they aren't connected.</summary>
    TimeSpan? WGIdleTime(ICommonSession player);
}

public sealed partial class AfkManager
{
    /// <inheritdoc/>
    public TimeSpan? WGIdleTime(ICommonSession player)
    {
        return _lastActionTimes.TryGetValue(player, out var last) ? _gameTiming.RealTime - last : null;
    }
}
