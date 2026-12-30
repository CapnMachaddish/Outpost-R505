using Content.Shared._Crescent.Hardpoints;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.Drydock;
using Content.Shared.Buckle.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Item;
using Content.Shared.Movement.Pulling.Components;
using Content.Server.Construction.Components;
using Content.Server.Power.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Drydock;

/// <summary>Putting a ship's own machines that came loose aboard it back where its plan has them, with all they hold.</summary>
public sealed partial class WGDrydockSystem
{
    /// <summary>
    /// Adds a return item when a snapshot entity is a machine lying loose aboard its ship and its spot is free, for the
    /// labor alone. True if the machine is loose, listed or not.
    /// </summary>
    private bool AddReturn(EntityUid ship, ShipRepairDataComponent data, WGDrydockConsoleComponent comp, Vector2i chunk, int specId,
        ShipRepairEntitySpecifier spec, List<WGDrydockWorkItem> items)
    {
        if (!TryGetLooseMachine(ship, spec, out var machine))
            return false;

        if (!TryComp<MapGridComponent>(ship, out var grid) || _hull.IsSpotTaken((ship, grid), spec, data))
            return true;

        items.Add(new WGDrydockWorkItem
        {
            Kind = WGDrydockWorkKind.Return,
            ChunkPos = chunk,
            SpecId = specId,
            Target = machine,
            Cost = comp.EntityLabor,
            LocalPos = spec.LocalPosition,
        });
        return true;
    }

    /// <summary>
    /// Moves a loose machine back to its spot and bolts it down. Never builds one: a machine gone since the quote stays
    /// gone. False if it couldn't be put back.
    /// </summary>
    private bool ApplyReturn(EntityUid ship, WGDrydockWorkItem item)
    {
        if (!TryComp<ShipRepairDataComponent>(ship, out var data) ||
            !TryComp<MapGridComponent>(ship, out var grid) ||
            !data.Chunks.TryGetValue(item.ChunkPos, out var chunk) ||
            !chunk.Entities.TryGetValue(item.SpecId, out var spec) ||
            !TryGetLooseMachine(ship, spec, out var machine) ||
            _map.GetTileRef(ship, grid, _hull.TileOf(ship, spec.LocalPosition)).Tile.IsEmpty ||
            _hull.IsSpotTaken((ship, grid), spec, data))
            return false;

        _transform.SetCoordinates(machine, Transform(machine), new EntityCoordinates(ship, spec.LocalPosition), spec.Rotation);
        return _transform.AnchorEntity(machine);
    }

    /// <summary>Whether a machine stands bolted down on the ship's own floor.</summary>
    private bool IsBoltedAboard(EntityUid ship, EntityUid machine)
    {
        return TryComp(machine, out TransformComponent? xform) && xform.ParentUid == ship && xform.Anchored;
    }

    /// <summary>
    /// The original of a snapshot entity, if it is a machine lying unbolted on the ship's own floor. Not a gun, which is
    /// rebuilt, nor anything carried, in a container, being pulled or with someone strapped to it.
    /// </summary>
    private bool TryGetLooseMachine(EntityUid ship, ShipRepairEntitySpecifier spec, out EntityUid machine)
    {
        if (!TryGetOriginal(spec, out machine))
            return false;

        var xform = Transform(machine);
        return xform.ParentUid == ship
               && !xform.Anchored
               && (HasComp<MachineComponent>(machine) || HasComp<ApcPowerReceiverComponent>(machine))
               && !HasComp<HardpointAnchorableOnlyComponent>(machine)
               && !HasComp<ItemComponent>(machine)
               && !(TryComp<PullableComponent>(machine, out var pullable) && pullable.BeingPulled)
               && !(TryComp<StrapComponent>(machine, out var strap) && strap.BuckledEntities.Count > 0);
    }
}
