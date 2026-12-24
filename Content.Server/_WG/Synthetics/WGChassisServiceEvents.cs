using Content.Shared.FixedPoint;

namespace Content.Server._WG.Synthetics;

/// <summary>What was done to a chassis.</summary>
public enum WGChassisRepair : byte
{
    /// <summary>A part was welded or hammered straight. The subject is the part.</summary>
    Mended,

    /// <summary>Something was used up on it, such as cable. The subject is the item.</summary>
    Treated,

    /// <summary>A limb was put back on. The subject is the limb.</summary>
    Refitted,

    /// <summary>A component or a cell was seated. The subject is the component.</summary>
    Installed,
}

/// <summary>Raised on a chassis each time someone repairs it by hand or in surgery.</summary>
[ByRefEvent]
public readonly record struct WGChassisRepairedEvent(EntityUid User, WGChassisRepair Kind, EntityUid Subject);

/// <summary>Raised on a chassis before a tick of overclocking heats it, to change by how much.</summary>
[ByRefEvent]
public record struct WGOverclockHeatEvent(FixedPoint2 Heat);

/// <summary>
/// Raised on a loose limb as someone puts it back on a chassis by hand: how much longer it takes, and whether its coupling
/// is left loose.
/// </summary>
[ByRefEvent]
public record struct WGLimbRefitEvent(EntityUid Body)
{
    public float DelayMultiplier = 1f;
    public bool Loose = true;
}
