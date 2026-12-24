using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceHarpy.Wind;

/// <summary>Lets the wind hold it up in flight, and is carried off by it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(WGWindRiderSystem))]
public sealed partial class WGWindRiderComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionRideWind";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>The weakest wind that holds it up. A drizzle blows at 0.4, a storm at 2.5 and a sandstorm at 4 or more.</summary>
    [DataField]
    public float LeastWind = 2f;

    /// <summary>How fast it drifts for each unit of wind, in tiles a second.</summary>
    [DataField]
    public float DriftShare = 0.25f;

    /// <summary>The fastest it drifts, in tiles a second. Half of walking speed.</summary>
    [DataField]
    public float MaxDrift = 1.25f;

    /// <summary>How hard the wind pulls, in tiles a second squared. Flying hard against it has to win.</summary>
    [DataField, AutoNetworkedField]
    public float Pull = 2f;

    /// <summary>Outer clothing that slows its wearer to less than this share is too heavy.</summary>
    [DataField]
    public float LightestDrag = 0.85f;

    /// <summary>The wind holds it up now.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Riding;

    /// <summary>Where the wind carries it, in tiles a second.</summary>
    [ViewVariables, AutoNetworkedField]
    public Vector2 Drift;
}