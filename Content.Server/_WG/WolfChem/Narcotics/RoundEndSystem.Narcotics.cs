using Content.Shared.CCVar;
using Content.Shared.GameTicking.Components;

namespace Content.Server.RoundEnd;

public sealed partial class RoundEndSystem
{
    /// <summary>
    /// How long the round has left as things stand: to the end of a running countdown, else of the one the auto-call will
    /// start. Null when no end is in sight, with the auto-call off or the round held open.
    /// </summary>
    public TimeSpan? WgTimeLeft()
    {
        if (ExpectedCountdownEnd is { } end)
            return end - _gameTiming.CurTime;

        // The same wait Update counts to.
        var wait = TimeSpan.FromMinutes(_cfg.GetCVar(_autoCalledBefore ? CCVars.EmergencyShuttleAutoCallExtensionTime : CCVars.EmergencyShuttleAutoCallTime));
        var rules = EntityQueryEnumerator<RoundEndTimeRuleComponent, ActiveGameRuleComponent>();
        while (rules.MoveNext(out _, out var rule, out _))
        {
            wait = rule.EndAt;
        }

        return wait <= TimeSpan.Zero || _shuttle.RoundEndDelayed
            ? null
            : AutoCallStartTime + wait + DefaultCountdownDuration - _gameTiming.CurTime;
    }
}
