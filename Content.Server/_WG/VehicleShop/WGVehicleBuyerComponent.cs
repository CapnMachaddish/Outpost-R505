using Robust.Shared.Network;

namespace Content.Server._WG.VehicleShop;

/// <summary>
/// Who bought a delivered vehicle and at which terminal, so it can be sold back from afar. Held for the round only, so
/// a copied hull doesn't carry it to a new owner.
/// </summary>
[RegisterComponent]
public sealed partial class WGVehicleBuyerComponent : Component
{
    [ViewVariables]
    public NetUserId Buyer;

    /// <summary>The terminal that sold it, whose rate buys it back.</summary>
    [ViewVariables]
    public EntityUid? Terminal;
}
