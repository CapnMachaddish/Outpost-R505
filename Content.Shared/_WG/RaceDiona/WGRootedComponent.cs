using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._WG.RaceDiona;

/// <summary>
/// A Diona with its roots in the ground. It can't walk until it has pulled them out. Nothing else holds it: whatever moves
/// it tears them loose.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGRootedComponent : Component
{
    /// <summary>Where it stands. The rest is known to the server only, as is this.</summary>
    [ViewVariables]
    public EntityCoordinates Spot;

    /// <summary>The map that spot was on. A ship that jumps takes the spot along, but not the map.</summary>
    [ViewVariables]
    public EntityUid? Map;

    /// <summary>The planter it stands in, or null in open ground.</summary>
    [ViewVariables]
    public EntityUid? Planter;

    [ViewVariables]
    public TimeSpan NextFeed;

    [ViewVariables]
    public TimeSpan NextLook;

    /// <summary>Whether it was too dark to do any good the last time it fed.</summary>
    [ViewVariables]
    public bool Dark;

    /// <summary>Whether its planter was out of water or nutrients the last time.</summary>
    [ViewVariables]
    public bool Spent;
}
