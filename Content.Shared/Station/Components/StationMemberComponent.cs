using Robust.Shared.GameStates;

namespace Content.Shared.Station.Components;

/// <summary>
/// Indicates that a grid is a member of the given station.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState] // WOLFGATE(Cyborgs): a client is told which grids share a station
public sealed partial class StationMemberComponent : Component
{
    /// <summary>
    /// Station that this grid is a part of.
    /// </summary>
    [DataField]
    public EntityUid Station = EntityUid.Invalid;

    // WOLFGATE(Cyborgs) START: a client is told which grids share a station
    /// <summary>The station as a client can compare it, since the station itself is never sent.</summary>
    [ViewVariables, AutoNetworkedField]
    public NetEntity? WGStation;
    // WOLFGATE END
}
