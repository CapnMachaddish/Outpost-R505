using System.Numerics;
using Robust.Shared.Containers;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;

namespace Content.Shared._WG.BodyRig;

// The circle a large body is hit in is as hard as any, or rays would pass it, so whatever looks for bodies by their
// fixtures finds it too. Where a body is and how far it reaches goes by the circle that moves it, and is asked here.
public sealed partial class BodyRigShapeSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The radii of the circles a large body moves and is hit in. False for any that has only one.</summary>
    private bool TryGetCircles(EntityUid uid, out float moves, out float hit)
    {
        moves = hit = 0f;
        if (!HasComp<BodyRigShapeComponent>(uid)
            || !TryComp<FixturesComponent>(uid, out var fixtures)
            || !fixtures.Fixtures.TryGetValue(HitFixture, out var outer)
            || !fixtures.Fixtures.TryGetValue(BodyFixture, out var inner)
            || inner.Shape is not PhysShapeCircle circle)
        {
            return false;
        }

        moves = circle.Radius;
        hit = outer.Shape.Radius;
        return true;
    }

    /// <summary>The room a body takes up, for what it has to fit into: that of the fixture that moves it.</summary>
    public Box2 Bounds(EntityUid uid, Box2 bounds)
    {
        return TryGetCircles(uid, out var moves, out _)
            ? Box2.CenteredAround(bounds.Center, new Vector2(moves * 2))
            : bounds;
    }

    /// <summary>Whether a body found on a tile is on it, and not only the circle it is hit in.</summary>
    public bool IsOnTile(EntityUid uid, EntityUid grid, Vector2i tile, ushort tileSize = 1)
    {
        if (!TryGetCircles(uid, out var moves, out _) || _container.IsEntityInContainer(uid))
            return true;

        var at = Vector2.Transform(_transform.GetWorldPosition(uid), _transform.GetInvWorldMatrix(grid));
        return (at - _lookup.GetLocalBounds(tile, tileSize).ClosestPoint(at)).Length() < moves;
    }

    /// <summary>Whether a body found around a point is that near, and not only the circle it is hit in.</summary>
    public bool IsNear(EntityUid uid, Vector2 point, float range)
    {
        return !TryGetCircles(uid, out var moves, out _)
               || (_transform.GetWorldPosition(uid) - point).Length() <= range + moves;
    }

    /// <summary>How far apart two bodies are, given the distance between all their fixtures and where each is.</summary>
    public float Distance(EntityUid uid, Vector2 at, EntityUid other, Vector2 otherAt, float distance)
    {
        var large = TryGetCircles(uid, out var moves, out var hit);
        if (!TryGetCircles(other, out var otherMoves, out var otherHit) && !large)
            return distance;

        // The circles have one centre, so what is between them is all there is to add.
        if (distance > 0f)
            return distance + (hit - moves) + (otherHit - otherMoves);

        var near = large ? at : _lookup.GetAABBNoContainer(uid, at, Angle.Zero).ClosestPoint(otherAt);
        var otherNear = otherHit > 0f ? otherAt : _lookup.GetAABBNoContainer(other, otherAt, Angle.Zero).ClosestPoint(at);
        return Math.Max(0f, (near - otherNear).Length() - moves - otherMoves);
    }
}
