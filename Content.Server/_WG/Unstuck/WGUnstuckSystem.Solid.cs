using System.Numerics;
using Content.Shared._WG.BodyRig;
using Content.Shared.Movement.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;

namespace Content.Server._WG.Unstuck;

public sealed partial class WGUnstuckSystem
{
    /// <summary>What a wall, window, door or other structure as tall as one is made of; machines and tables aren't.</summary>
    private const int WallLayers = (int) (CollisionGroup.Impassable | CollisionGroup.HighImpassable);

    /// <summary>The barriers round the map being searched: the middle of each, and how far in from there its line is.</summary>
    private readonly List<(Vector2 Centre, float Radius)> _barriers = new();

    /// <summary>A body as it fits among solid things: the hard fixture that moves it, and how wide it is.</summary>
    private readonly record struct Frame(EntityUid Uid, PhysicsComponent Body, Fixture Fixture, int Mask, int Layer, float Radius);

    private bool TryGetFrame(EntityUid uid, TransformComponent xform, out Frame frame)
    {
        frame = default;
        if (!_physicsQuery.TryComp(uid, out var body) || !_fixturesQuery.TryComp(uid, out var fixtures))
            return false;

        // Only what stops it counts: what it merely senses, such as the table it has climbed onto, doesn't.
        Fixture? first = null;
        var mask = 0;
        var layer = 0;
        foreach (var (id, fixture) in fixtures.Fixtures)
        {
            if (!fixture.Hard || id == BodyRigShapeSystem.HitFixture)
                continue;

            first ??= fixture;
            mask |= fixture.CollisionMask;
            layer |= fixture.CollisionLayer;
        }

        if (first == null)
            return false;

        var size = _shape.Bounds(uid, _lookup.GetWorldAABB(uid, xform)).Size;
        frame = new Frame(uid, body, first, mask, layer, MathF.Min(size.X, size.Y) / 2f);
        return true;
    }

    /// <summary>The first solid thing a circle of this radius around a world point would be inside, for this body.</summary>
    private EntityUid? FindSolid(Frame frame, MapId mapId, Vector2 world, float radius)
    {
        radius = MathF.Max(radius, 0.01f);
        var box = new Box2Rotated(Box2.CenteredAround(world, new Vector2(radius * 2)));
        foreach (var other in StaticIntersecting(mapId, box))
        {
            // Measured to the thing's own shape, so it makes no difference which way its ship is turned.
            if (other != frame.Uid
                && Blocks(frame, other, 0)
                && _physics.TryGetNearest(other, new MapCoordinates(world, mapId), out _, out var distance)
                && distance < radius)
                return other;
        }

        return null;
    }

    /// <summary>Whether a wall, window, door or the like is anchored on the tile and would stop the body.</summary>
    private bool HasWall(Frame frame, Entity<MapGridComponent> grid, Vector2i indices)
    {
        var anchored = _map.GetAnchoredEntities(grid, grid.Comp, indices);
        while (anchored.MoveNext(out var uid))
        {
            if (Blocks(frame, uid.Value, WallLayers))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Notes the barriers on a map, such as the one round a planet. Each is one unanchored entity in the middle of its own
    /// ring, so looking for walls on tiles misses it.
    /// </summary>
    private void FindBarriers(MapId mapId)
    {
        _barriers.Clear();
        var query = EntityQueryEnumerator<BoundaryComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != mapId)
                continue;

            var centre = _transform.GetWorldPosition(xform);
            if (_physics.TryGetNearest(uid, new MapCoordinates(centre, mapId), out _, out var radius))
                _barriers.Add((centre, radius));
        }
    }

    /// <summary>Whether a world point is outside any barrier <see cref="FindBarriers"/> noted.</summary>
    private bool BeyondBarrier(Vector2 world)
    {
        foreach (var (centre, radius) in _barriers)
        {
            if (Vector2.DistanceSquared(world, centre) > radius * radius)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the physics step would stop the body at a static structure, on any of these collision layers if given.
    /// </summary>
    private bool Blocks(Frame frame, EntityUid other, int layers)
    {
        if (_gridQuery.HasComp(other)
            || !_physicsQuery.TryComp(other, out var body)
            || !body.CanCollide
            || body.BodyType != BodyType.Static
            || !_fixturesQuery.TryComp(other, out var fixtures))
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard
                || (fixture.CollisionLayer & frame.Mask) == 0 && (fixture.CollisionMask & frame.Layer) == 0
                || layers != 0 && (fixture.CollisionLayer & layers) == 0)
                continue;

            // Flaps someone crawls under, a faction's own barriers and the like let some bodies through.
            var ours = new PreventCollideEvent(frame.Uid, other, frame.Body, body, frame.Fixture, fixture);
            RaiseLocalEvent(frame.Uid, ref ours);
            if (ours.Cancelled)
                continue;

            var theirs = new PreventCollideEvent(other, frame.Uid, body, frame.Body, fixture, frame.Fixture);
            RaiseLocalEvent(other, ref theirs);
            if (!theirs.Cancelled)
                return true;
        }

        return false;
    }
}
