using Robust.Shared.Network;

namespace Content.Server._WG.ShipAi;

/// <summary>
/// A ship its own AI bought. Its deed was on the card in the core, so while the ship is registered to that buyer an ID
/// reissue leaves the deed alone, even once the card is gone. A copy of the ship is an ordinary one.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGAiBoughtShipComponent : Component
{
    [ViewVariables]
    public NetUserId? Buyer;
}
