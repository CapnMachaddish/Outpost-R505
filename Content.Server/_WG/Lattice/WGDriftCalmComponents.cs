using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Lattice;

/// <summary>A person whose company counts for more than one crewmate's against Drift.</summary>
[RegisterComponent]
public sealed partial class WGDriftSteadierComponent : Component
{
    /// <summary>How many calm crewmates this one is worth.</summary>
    [DataField]
    public int Worth = 1;
}

/// <summary>
/// Someone or something keeps a share of the Drift a person feels off them for now. It changes nothing about their ship, and
/// the Choir still sees them as they are.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGDriftCalmedComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>The share kept off, 0 to 1.</summary>
    [DataField]
    public float Share;
}
