using Robust.Shared.Timing;

namespace Content.Shared._WG.Performance;

/// <summary>
/// Spreads a periodic per-entity job over the ticks of its period, so systems on the same interval don't all land on
/// one long frame. Each entity keeps its own tick, so it still runs once per period.
/// </summary>
public static class WGTickSpread
{
    /// <summary>Ticks in an interval of this many seconds, at least one.</summary>
    public static int Period(IGameTiming timing, float seconds)
    {
        return Math.Max(1, (int) MathF.Round(seconds * timing.TickRate));
    }

    /// <summary>Whether an entity's turn falls on this tick.</summary>
    public static bool Due(EntityUid uid, GameTick tick, int period)
    {
        return period <= 1 || (uint) uid.Id % (uint) period == tick.Value % (uint) period;
    }

    /// <summary>
    /// Whether an entity's turn fell on this tick or the ones since the last walk, for a system that only walks its set
    /// every so many ticks. One that walks on schedule finds each entity once per period.
    /// </summary>
    public static bool DueSince(EntityUid uid, GameTick tick, int period, int walkTicks)
    {
        if (period <= walkTicks)
            return true;

        var length = (uint) period;
        var since = (tick.Value % length + length - (uint) uid.Id % length) % length;
        return since < (uint) walkTicks;
    }
}
