using Robust.Shared.GameStates;

namespace Content.Shared._WG.ShipRepair;

/// <summary>
/// A part rebuilt on a payment that covered one rebuild. It is off its ship's snapshot, but still belongs where it was
/// recorded, so the ship's own parts that overlap it there can be rebuilt. It gives no further rebuild.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPaidRebuildComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Ship;

    /// <summary>The hull tile it was rebuilt on.</summary>
    [DataField, AutoNetworkedField]
    public Vector2i Tile;
}
