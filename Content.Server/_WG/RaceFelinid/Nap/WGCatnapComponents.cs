using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceFelinid.Nap;

/// <summary>Naps in laps, by hearths, in bags and up on perches.</summary>
[RegisterComponent, Access(typeof(WGCatnapSystem))]
public sealed partial class WGCatnapComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionCatnap";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>How far above the middle of whoever it naps on it is drawn, in tiles.</summary>
    [DataField]
    public float LapRaise = 0.2f;

    /// <summary>How close a lap has to be, in tiles.</summary>
    [DataField]
    public float Reach = 1.2f;
}

/// <summary>Napping right now.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGCatnapSystem))]
public sealed partial class WGNappingComponent : Component
{
    /// <summary>When the nap next gives comfort.</summary>
    [ViewVariables]
    public TimeSpan NextComfort;

    /// <summary>Whose lap it is in; null for none.</summary>
    [ViewVariables]
    public EntityUid? Lap;
}

/// <summary>Has a Felinid asleep in their lap.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGCatnapSystem))]
public sealed partial class WGLapComponent : Component
{
    [ViewVariables]
    public EntityUid Cat;
}
