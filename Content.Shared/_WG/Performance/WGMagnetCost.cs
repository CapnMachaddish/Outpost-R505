using Robust.Shared.Timing;

namespace Content.Shared._WG.Performance;

/// <summary>What the pickup magnets that were due on one tick cost, for the slow-tick log.</summary>
public struct WGMagnetCost
{
    public GameTick Tick;
    public double Ms;

    /// <summary>Magnets that looked for items, the loose things in their range and what they took.</summary>
    public int Magnets;
    public int Found;
    public int Taken;

    /// <summary>The parts of <see cref="Ms"/> spent looking and putting items away.</summary>
    public double LookupMs;
    public double InsertMs;

    /// <summary>The magnet that took longest, and how many things were in its range.</summary>
    public EntityUid Slowest;
    public double SlowestMs;
    public int SlowestFound;
}
