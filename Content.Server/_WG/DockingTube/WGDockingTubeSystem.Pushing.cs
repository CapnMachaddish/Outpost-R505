using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._WG.DockingTube;

// Pushing people and things adrift out of the way of the passage. They are slid aside at walking pace and left with the
// speed they had, and only ever into open space: with a hull or something fixed on every side, the passage stops instead.
public sealed partial class WGDockingTubeSystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;

    /// <summary>The first thing on a tile that has nowhere to go, or null.</summary>
    private EntityUid? FindStuck(Mount mount, int index, List<EntityUid> loose)
    {
        foreach (var uid in loose)
        {
            if (!HasComp<PhysicsComponent>(uid) || FindWay(mount, index, uid) == null)
                return uid;
        }

        return null;
    }

    /// <summary>Sets what is on a tile moving to its free side, at the ship's own speed and a little more.</summary>
    private void Push(Entity<WGDockingTubeComponent> ent, Mount mount, int index, List<EntityUid> loose)
    {
        var turn = _transform.GetWorldRotation(mount.Grid);
        foreach (var uid in loose)
        {
            if (!TryComp<PhysicsComponent>(uid, out var body) || FindWay(mount, index, uid) is not { } way)
                continue;

            ent.Comp.Pushed.TryAdd(uid, body.LinearVelocity);
            var at = _transform.ToCoordinates(mount.Grid, _transform.GetMapCoordinates(uid)).Position;
            var drift = _physics.GetLinearVelocity(mount.Grid, at);
            _physics.WakeBody(uid, body: body);
            _physics.SetLinearVelocity(uid, drift + turn.RotateVec(way) * ent.Comp.PushSpeed, body: body);
        }
    }

    /// <summary>Gives what was pushed the speed it had before.</summary>
    private void LetGo(Entity<WGDockingTubeComponent> ent)
    {
        ent.Comp.Pushes = 0;
        foreach (var (uid, speed) in ent.Comp.Pushed)
        {
            if (!TerminatingOrDeleted(uid) && TryComp<PhysicsComponent>(uid, out var body) && Transform(uid).ParentUid == Transform(uid).MapUid)
                _physics.SetLinearVelocity(uid, speed, body: body);
        }

        ent.Comp.Pushed.Clear();
    }

    /// <summary>Which way off a tile is free for a thing, on the grid: the side it is nearer to, the other, or straight on.</summary>
    private Vector2? FindWay(Mount mount, int index, EntityUid uid)
    {
        var tile = mount.Tile(index);
        var side = new Vector2i(-mount.Outward.Y, mount.Outward.X);
        var at = _transform.ToCoordinates(mount.Grid, _transform.GetMapCoordinates(uid)).Position;
        if (Vector2.Dot(at - _maps.GridTileToLocal(mount.Grid, mount.GridComp, tile).Position, side) < 0f)
            side = -side;

        foreach (var way in new[] { side, -side, mount.Outward })
        {
            if (FindBlocker(mount, tile + way) == null)
                return way;
        }

        return null;
    }
}
