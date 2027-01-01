using Content.Shared.Whitelist;

namespace Content.Server._WG.MachineMagnet;

/// <summary>
/// A switchable magnet on a powered machine: it offers the machine loose items lying in range, one scan a second.
/// </summary>
[RegisterComponent, Access(typeof(WGMachineMagnetSystem))]
public sealed partial class WGMachineMagnetComponent : Component
{
    [DataField]
    public bool Enabled;

    [DataField]
    public float Range = 2f;

    /// <summary>Items the magnet offers; null offers everything.</summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    [ViewVariables]
    public TimeSpan NextScan;
}

/// <summary>Raised on a machine for each loose item its magnet reaches. The machine stores the item if it takes it.</summary>
[ByRefEvent]
public record struct WGMachineMagnetPullEvent(EntityUid Item)
{
    /// <summary>Set when the machine stored the item.</summary>
    public bool Taken;

    /// <summary>Set when the machine has no room for anything, which ends the scan.</summary>
    public bool Full;
}
