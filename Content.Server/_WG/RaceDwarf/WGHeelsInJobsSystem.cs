using System.Linq;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Shared._Mono.ShipRepair;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.Caverns;
using Content.Shared._WG.RaceDwarf;
using Content.Shared._WG.ShipRepair;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Nyanotrasen.Digging;
using Content.Shared.Repairable;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDwarf;

/// <summary>
/// Which do-afters are a job a dwarf can dig its heels in for: a list of kinds, so that anything new in the game is left out
/// until somebody adds it. Never on people, loose items, weapons, doors or bombs, and never taking something apart.
/// </summary>
public sealed partial class WGHeelsInJobsSystem : EntitySystem
{
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public bool IsJob(DoAfterArgs args)
    {
        var ev = args.Event;
        if (ev is SharedToolSystem.ToolDoAfterEvent tool)
            ev = tool.WrappedEvent;

        return ev switch
        {
            // Mining.
            WGKnockDoAfterEvent or EarthDiggingDoAfterEvent or WGCavernShaftDigDoAfterEvent => true,
            // Repairs.
            RepairFinishedEvent => args.Target is { } broken && IsFit(broken),
            ShipRepairDoAfterEvent repair => IsFitRepair(repair),
            WGHullReattachDoAfterEvent => true,
            // Building.
            ConstructionInteractDoAfterEvent => args.Target is { } build && IsFit(build) && IsBuildingUp(build),
            _ => false,
        };
    }

    private bool IsFit(EntityUid target)
    {
        return !HasComp<MobStateComponent>(target)
               && !HasComp<ItemComponent>(target)
               && !HasComp<DoorComponent>(target)
               && !HasComp<GunComponent>(target)
               && !HasComp<ExplosiveComponent>(target);
    }

    private bool IsFitToMake(EntProtoId? made)
    {
        if (made is not { } id || !_proto.TryIndex(id, out var proto))
            return true;

        return !proto.HasComp<DoorComponent>(Factory)
               && !proto.HasComp<GunComponent>(Factory)
               && !proto.HasComp<ExplosiveComponent>(Factory);
    }

    /// <summary>A ship repair puts back a tile or one recorded thing, which could be a door or a gun.</summary>
    private bool IsFitRepair(ShipRepairDoAfterEvent repair)
    {
        if (repair.RepairId is not { } id)
            return true;

        return TryComp<ShipRepairDataComponent>(repair.TargetGrid, out var data)
               && data.Chunks.TryGetValue(SharedMapSystem.GetChunkIndices(repair.TargetGridIndices, data.ChunkSize), out var chunk)
               && chunk.Entities.TryGetValue(id, out var spec)
               && spec.ProtoIndex >= 0
               && spec.ProtoIndex < data.EntityPalette.Count
               && IsFitToMake(data.EntityPalette[spec.ProtoIndex]);
    }

    /// <summary>Whether the step under way brings the build closer to done, and what it is to become is fit too.</summary>
    private bool IsBuildingUp(EntityUid target)
    {
        if (!TryComp<ConstructionComponent>(target, out var construction)
            || _construction.GetCurrentEdge(target, construction) is not { } edge
            || !_proto.TryIndex<ConstructionGraphPrototype>(construction.Graph, out var graph)
            || graph.Start is not { } start
            || graph.Path(start, edge.Target) is not { } next
            || graph.Path(start, construction.Node) is not { } now
            || next.Length <= now.Length)
            return false;

        if (!IsFitToMake(NodeEntity(graph, edge.Target)) || construction.TargetNode is { } goal && !IsFitToMake(NodeEntity(graph, goal)))
            return false;

        // A machine frame turns into whatever its board is for.
        return !TryComp<MachineFrameComponent>(target, out var frame)
               || frame.BoardContainer.ContainedEntities.All(board =>
                   !TryComp<MachineBoardComponent>(board, out var machine) || IsFitToMake(machine.Prototype));
    }

    private EntProtoId? NodeEntity(ConstructionGraphPrototype graph, string node)
    {
        return graph.Nodes.TryGetValue(node, out var found)
               && found.Entity.GetId(null, null, new GraphNodeEntityArgs(EntityManager)) is { } id
            ? new EntProtoId(id)
            : (EntProtoId?) null;
    }
}
