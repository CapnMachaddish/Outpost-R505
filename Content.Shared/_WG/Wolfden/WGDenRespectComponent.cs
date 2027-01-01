using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._WG.Wolfden;

/// <summary>Nobody starts building this close to it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(WGDenRespectSystem))]
public sealed partial class WGDenRespectComponent : Component
{
    /// <summary>In tiles from its middle.</summary>
    [DataField, AutoNetworkedField]
    public float Radius = 7f;
}

/// <summary>Raised when somebody is about to start a structure, or to put one up with an RCD.</summary>
[ByRefEvent]
public record struct WGBuildHereAttemptEvent(EntityUid User, EntityCoordinates Where)
{
    /// <summary>Why not, for the one who is building. Null lets them.</summary>
    public string? Refused;
}