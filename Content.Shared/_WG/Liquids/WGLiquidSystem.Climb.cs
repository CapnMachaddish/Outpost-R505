using System.Numerics;
using Content.Shared.DoAfter;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Liquids;

/// <summary>One attempt to cross a particular rim while holding the same movement direction.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPoolClimbEvent : DoAfterEvent
{
    public NetEntity Grid;
    public Vector2i From;
    public Vector2i To;
    public MoveButtons Direction;

    public override DoAfterEvent Clone() => new WGPoolClimbEvent
        { Grid = Grid, From = From, To = To, Direction = Direction };
}

public sealed partial class WGLiquidSystem
{
    [Dependency] private SharedDoAfterSystem _climbs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetManager _net = default!;

    private void InitializePoolClimb()
    {
        SubscribeLocalEvent<InputMoverComponent, DoAfterAttemptEvent<WGPoolClimbEvent>>(OnPoolClimb);
    }

    private void OnPoolClimb(Entity<InputMoverComponent> ent, ref DoAfterAttemptEvent<WGPoolClimbEvent> args)
    {
        if (!ent.Comp.CanMove || (ent.Comp.HeldMoveButtons & MoveButtons.AnyDirection) != args.Event.Direction ||
            Transform(ent).ParentUid != GetEntity(args.Event.Grid))
            args.Cancel();
    }

    /// <summary>Gate only a grounded step up onto the deck. Physics still owns the actual crossing.</summary>
    internal bool CanLeavePool(Entity<InputMoverComponent> ent, TransformComponent xf, ContentTileDefinition bed,
        Vector2 worldStep, Vector2 wish)
    {
        if (xf.GridUid is not { } grid || xf.ParentUid != grid || !TryComp<MapGridComponent>(grid, out var map))
            return true;

        var step = (-_transform.GetWorldRotation(grid)).RotateVec(worldStep);
        var from = (xf.LocalPosition / map.TileSize).Floored();
        var to = ((xf.LocalPosition + step) / map.TileSize).Floored();
        if (from == to || !_map.TryGetTile(map, to, out var next) || next.IsEmpty ||
            !HasComp<MobStateComponent>(ent) || !TryComp<DoAfterComponent>(ent, out var actions))
            return true;

        var dest = _turf.GetContentTileDefinition(next);
        if (dest.WGBasinDepth > 0 || dest.WGLiquidDepth > 0 || Bridged(grid, map, from) ||
            At(grid, from, _map.GetTileRef(grid, map, from).Tile).Flood)
            return true;

        // Completed actions remain replicated briefly. Only this edge may use that crossing window.
        foreach (var action in actions.DoAfters.Values)
        {
            if (action.Cancelled || action.Args.Event is not WGPoolClimbEvent climb)
                continue;
            if (climb.From == from && climb.To == to && GetEntity(climb.Grid) == grid)
                return action.Completed;
        }

        var direction = ent.Comp.HeldMoveButtons & MoveButtons.AnyDirection;
        if (_net.IsClient || direction == MoveButtons.None || Vector2.Dot(wish, worldStep) <= 0f)
            return false;

        var ev = new WGPoolClimbEvent { Grid = GetNetEntity(grid), From = from, To = to, Direction = direction };
        var duration = bed.ID == "ParaFloorPlasteelReactorPoolLadder" ? 0.4f : 1f;
        var args = new DoAfterArgs(EntityManager, ent, duration, ev, ent)
        {
            AttemptFrequency = AttemptFrequency.EveryTick,
            BreakOnMove = true,
            BreakOnDamage = true,
            CancelDuplicate = false,
            RequireCanInteract = false,
        };
        // Instant actions complete synchronously and never enter the active list.
        return _climbs.TryStartDoAfter(args, out var id, actions) &&
               (id == null || !actions.DoAfters.ContainsKey(id.Value.Index));
    }
}
