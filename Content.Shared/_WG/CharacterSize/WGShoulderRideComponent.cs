using Robust.Shared.GameStates;

namespace Content.Shared._WG.CharacterSize;

/// <summary>A temporary, single-passenger strap on a consenting carrier.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGShoulderRideComponent : Component
{
    /// <summary>The only rider allowed on this strap, checked on the server.</summary>
    public EntityUid Rider;
}
