using System.Numerics;
using Content.Shared.Ghost;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.ThrowSweep;

public sealed partial class WGThrowSweepSystem
{
    /// <summary>
    /// How near a grid must be, in metres, to a player in space to be swept for them: further than the tip of the longest
    /// ship, turning as fast as it can, moves in a step.
    /// </summary>
    private const float GridReach = 15f;

    /// <summary>How near another grid must be, in metres, to the one a player is on to be swept for them.</summary>
    private const float NeighbourReach = 30f;

    /// <summary>A grid turning faster than this, in radians a second, counts as moving however slowly it goes.</summary>
    private const float TurnSpeed = 0.3f;

    /// <summary>How far short of a wall's face to measure the way out of it from.</summary>
    private const float Approach = 0.1f;

    private static readonly TimeSpan NeighbourInterval = TimeSpan.FromSeconds(0.5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;

    /// <summary>Where each player was before the step, as seen from a grid they could meet a wall of.</summary>
    private readonly List<(EntityUid Uid, EntityUid Grid, Vector2 LocalStart)> _players = new();

    /// <summary>The grids near each grid a player is on, found twice a second.</summary>
    private readonly Dictionary<EntityUid, List<EntityUid>> _neighbours = new();

    private List<Entity<MapGridComponent>> _nearGrids = new();
    private TimeSpan _nextNeighbours;

    private void TrackPlayers()
    {
        if (_timing.CurTime >= _nextNeighbours)
        {
            _nextNeighbours = _timing.CurTime + NeighbourInterval;
            _neighbours.Clear();
        }

        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var player, out _, out var playerXform))
        {
            if (playerXform.MapUid is not { } map || _ghostQuery.HasComp(player))
                continue;

            // What carries them moves them: a mech, a vehicle's saddle.
            var uid = player;
            var xform = playerXform;
            while (xform.ParentUid.IsValid() && xform.ParentUid != map && xform.ParentUid != xform.GridUid)
            {
                uid = xform.ParentUid;
                xform = Transform(uid);
            }

            // One asleep counts: a crash wakes and throws its crew later in the same step.
            if (!_physicsQuery.TryComp(uid, out var body) || body.BodyType == BodyType.Static || !body.CanCollide)
                continue;

            var position = _transform.GetWorldPosition(xform);
            if (xform.GridUid is { } grid)
            {
                Track(uid, grid, position);
                foreach (var near in Neighbours(grid, xform.MapID))
                {
                    if (!TerminatingOrDeleted(near) && MovesPast(grid, near))
                        Track(uid, near, position);
                }

                continue;
            }

            _nearGrids.Clear();
            _map.FindGridsIntersecting(xform.MapID, Box2.CenteredAround(position, new Vector2(GridReach * 2)), ref _nearGrids,
                approx: true, includeMap: false);
            foreach (var near in _nearGrids)
            {
                Track(uid, near, position);
            }
        }
    }

    private void Track(EntityUid uid, EntityUid grid, Vector2 position)
    {
        _players.Add((uid, grid, Vector2.Transform(position, _transform.GetInvWorldMatrix(grid))));
    }

    private List<EntityUid> Neighbours(EntityUid grid, MapId mapId)
    {
        if (_neighbours.TryGetValue(grid, out var found))
            return found;

        found = new List<EntityUid>();
        _neighbours[grid] = found;

        // A planet's surface is a grid too, and as big as its map.
        if (HasComp<MapComponent>(grid) || !_gridQuery.TryComp(grid, out var comp))
            return found;

        _nearGrids.Clear();
        var bounds = _transform.GetWorldMatrix(grid).TransformBox(comp.LocalAABB).Enlarged(NeighbourReach);
        _map.FindGridsIntersecting(mapId, bounds, ref _nearGrids, approx: true, includeMap: false);
        foreach (var near in _nearGrids)
        {
            if (near.Owner != grid)
                found.Add(near.Owner);
        }

        return found;
    }

    /// <summary>Whether two grids move fast enough past each other for one's walls to cross someone aboard the other.</summary>
    private bool MovesPast(EntityUid grid, EntityUid other)
    {
        return _physicsQuery.TryComp(grid, out var ours)
               && _physicsQuery.TryComp(other, out var theirs)
               && ((ours.LinearVelocity - theirs.LinearVelocity).LengthSquared() > _sweepSpeed * _sweepSpeed
                   || MathF.Abs(ours.AngularVelocity - theirs.AngularVelocity) > TurnSpeed);
    }

    private void SweepPlayers(float frameTime)
    {
        foreach (var (uid, grid, localStart) in _players)
        {
            if (_skipped.Contains(uid)
                || TerminatingOrDeleted(uid)
                || TerminatingOrDeleted(grid)
                || !TryComp(uid, out TransformComponent? xform)
                || xform.MapID == MapId.Nullspace
                || xform.MapID != Transform(grid).MapID)
                continue;

            // Both ends as the grid sees them, so it doesn't matter which of the two moved.
            var start = Vector2.Transform(localStart, _transform.GetWorldMatrix(grid));
            var end = _transform.GetWorldPosition(xform);
            var travel = end - start;
            var distance = travel.Length();
            if (distance <= _sweepSpeed * frameTime)
                continue;

            if (!_physicsQuery.TryComp(uid, out var body)
                || !_fixturesQuery.TryComp(uid, out var fixtures)
                || !TryGetHardFixture(fixtures, out var ourFixture, out var mask))
                continue;

            var direction = travel / distance;
            var nearest = float.MaxValue;
            var wall = EntityUid.Invalid;
            foreach (var hit in _physics.IntersectRay(xform.MapID, new CollisionRay(start, direction, mask), distance, uid, false))
            {
                if (hit.Distance < nearest
                    && Transform(hit.HitEntity).GridUid == grid
                    && IsWall(uid, body, ourFixture, hit.HitEntity))
                {
                    nearest = hit.Distance;
                    wall = hit.HitEntity;
                }
            }

            if (!wall.IsValid())
                continue;

            // Up to the wall, then straight out from its face until the whole body is clear, even one already pressed into
            // it: otherwise the next step starts inside the wall and sees no face to cross.
            var size = _lookup.GetWorldAABB(uid, xform).Size;
            var clear = MathF.Min(size.X, size.Y) / 2f + Gap;
            var at = start + direction * (nearest - Approach);
            if (_physics.TryGetNearest(wall, new MapCoordinates(at, xform.MapID), out var face, out var away) && away < clear)
            {
                var outward = at - face;
                at += (outward.LengthSquared() > 1e-6f ? outward.Normalized() : -direction) * (clear - away);
            }

            _transform.SetWorldPosition((uid, xform), at);

            // Stopped against the hull, they go along with it, at the speed that part of it moves. A planet's surface has no
            // body and doesn't move.
            var along = _physicsQuery.TryComp(grid, out var gridBody)
                ? _physics.GetLinearVelocity(grid, Vector2.Transform(at, _transform.GetInvWorldMatrix(grid)), gridBody)
                : Vector2.Zero;
            if (_gridQuery.HasComp(xform.ParentUid) && xform.ParentUid != xform.MapUid)
                along -= _physics.GetLinearVelocity(xform.ParentUid, xform.LocalPosition);
            _physics.SetLinearVelocity(uid, along, body: body);
        }

        _players.Clear();
    }
}
