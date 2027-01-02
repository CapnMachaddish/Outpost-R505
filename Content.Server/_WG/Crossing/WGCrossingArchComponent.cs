using Content.Shared._WG.Shards;

namespace Content.Server._WG.Crossing;

/// <summary>An arch on a planet that leads to the other server while there is room on it.</summary>
[RegisterComponent, Access(typeof(WGCrossingArchSystem))]
public sealed partial class WGCrossingArchComponent : Component
{
    /// <summary>The ID of the planet's surface. Whoever goes through comes out on the same planet over there.</summary>
    [DataField]
    public string Planet = string.Empty;

    [ViewVariables]
    public WGGateState State;
}
