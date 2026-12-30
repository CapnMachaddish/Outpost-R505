using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.ShipRepair;

namespace Content.Shared._Mono.ShipRepair;

public abstract partial class SharedShipRepairSystem
{
    /// <summary>
    /// Takes a part just rebuilt off its ship's snapshot if its owner paid to record it, as a payment covers one
    /// rebuild. The part keeps its place among those it overlaps. False for the ship's own parts, which stay.
    /// </summary>
    public bool WgSpendCover(EntityUid ship, ShipRepairDataComponent data, ShipRepairChunk chunk, int id)
    {
        if (!chunk.Entities.TryGetValue(id, out var spec) || !spec.WgOnce)
            return false;

        if (TryGetEntity(spec.OriginalEntity, out var rebuilt) && !TerminatingOrDeleted(rebuilt.Value))
        {
            var paid = EnsureComp<WGPaidRebuildComponent>(rebuilt.Value);
            paid.Ship = ship;
            paid.Tile = _wgSections.TileOf(ship, spec.LocalPosition);
            Dirty(rebuilt.Value, paid);
        }

        chunk.Entities.Remove(id);
        Dirty(ship, data);
        return true;
    }
}
