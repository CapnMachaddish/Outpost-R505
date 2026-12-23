namespace Content.Server._WG.ShipSmite;

/// <summary>A ship being shaken by <see cref="WGShipSmiteSystem"/>. Gone once the last pulse is over.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGShipSmiteSystem))]
public sealed partial class WGShipSmiteComponent : Component
{
    /// <summary>Pulses still to come.</summary>
    [ViewVariables]
    public int PulsesLeft;

    /// <summary>When the next pulse starts, or the smite ends if none are left.</summary>
    [ViewVariables]
    public TimeSpan NextPulse;

    /// <summary>Which way the current pulse throws, as seen from the ship.</summary>
    [ViewVariables]
    public Angle Direction;

    /// <summary>What the current pulse has yet to throw; taken from the end.</summary>
    public readonly List<EntityUid> Queue = new();
}
