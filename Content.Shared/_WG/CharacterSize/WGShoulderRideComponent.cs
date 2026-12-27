using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._WG.CharacterSize;

/// <summary>A temporary, single-passenger strap on a consenting carrier.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGShoulderRideComponent : Component
{
    /// <summary>The only rider allowed on this strap, checked on the server.</summary>
    public EntityUid Rider;

    /// <summary>Where the carrier last stood, for a rider who is set down as the carrier goes into something. Server only.</summary>
    public EntityCoordinates Spot;
}
