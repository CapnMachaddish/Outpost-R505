using Content.Shared._WG.ChatLimits;
using Content.Shared.CCVar;
using Content.Shared.Players.RateLimiting;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.Chat.Managers;

internal sealed partial class ChatManager
{
    [Dependency] private IGameTiming _wgTiming = default!;

    /// <summary>Characters each player has sent in the current rate-limit period, and when that period began.</summary>
    private readonly Dictionary<NetUserId, (TimeSpan Start, int Chars)> _wgCharBudget = new();

    /// <summary>Refuses a player's message over <paramref name="limit"/> characters, telling them the limit.</summary>
    public bool MessageCharacterLimit(ICommonSession? player, string message, int limit)
    {
        if (player == null || message.Length <= limit)
            return false;

        DispatchServerMessage(player, Loc.GetString("chat-manager-max-message-length-exceeded-message", ("limit", limit)));
        WgRefuse(player);
        return true;
    }

    /// <summary>
    /// Counts a message's characters against the player's budget for the rate-limit period, so a few very long
    /// messages are limited the way many short ones are. Admins aren't limited.
    /// </summary>
    public RateLimitStatus WgHandleCharRateLimit(ICommonSession player, int chars)
    {
        var budget = _configurationManager.GetCVar(WGChatLimitCVars.RateLimitChars);
        if (budget <= 0 || _adminManager.IsAdmin(player))
            return RateLimitStatus.Allowed;

        var period = TimeSpan.FromSeconds(_configurationManager.GetCVar(CCVars.ChatRateLimitPeriod));
        var now = _wgTiming.RealTime;

        if (_wgCharBudget.Count > 512)
            WgPruneCharBudget(now, period);

        if (!_wgCharBudget.TryGetValue(player.UserId, out var entry) || now - entry.Start >= period)
            entry = (now, 0);

        entry.Chars += chars;
        _wgCharBudget[player.UserId] = entry;
        if (entry.Chars <= budget)
            return RateLimitStatus.Allowed;

        DispatchServerMessage(player, Loc.GetString("chat-manager-rate-limited"), suppressLog: true);
        WgRefuse(player);
        return RateLimitStatus.Blocked;
    }

    private void WgPruneCharBudget(TimeSpan now, TimeSpan period)
    {
        var stale = new List<NetUserId>();
        foreach (var (user, entry) in _wgCharBudget)
        {
            if (now - entry.Start >= period)
                stale.Add(user);
        }

        foreach (var user in stale)
        {
            _wgCharBudget.Remove(user);
        }
    }
}
