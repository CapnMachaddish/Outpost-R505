using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Drydock;

/// <summary>
/// A refit that replaces a ship's hull walls with better ones in place, such as plastitanium with durasteel. Its units
/// are walls; it has a single tier, and can be bought for one side of the ship. Repairs rebuild the new walls from the
/// ship's snapshot, so the line itself isn't owned.
/// </summary>
public sealed partial class WGHullPlatingRefit : WGShipRefitEffect<WGHullPlatingRefit>
{
    /// <inheritdoc/>
    public override bool Owned => false;

    /// <summary>Each wall and the one that replaces it.</summary>
    [DataField(required: true)]
    public Dictionary<EntProtoId, EntProtoId> Plating = new();
}
