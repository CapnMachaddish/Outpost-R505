using System.Numerics;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Robust.Shared.Map;

namespace Content.Shared._WG.Xenonids.Targeting;

/// <summary>Resolves the same Sapper footprint for the action preview and the cast.</summary>
public sealed partial class XenoSapperTargetingSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private static readonly Vector2[] Samples =
    {
        Vector2.Zero, new(-0.3f, -0.3f), new(0.3f, -0.3f), new(-0.3f, 0.3f), new(0.3f, 0.3f),
    };

    /// <summary>Snap to a deck tile or keep the exact aim point in open space.</summary>
    public EntityCoordinates Center(MapCoordinates target)
    {
        if (!_map.TryFindGridAt(target, out var uid, out var grid))
            return _transform.ToCoordinates(target);

        return _map.GridTileToLocal(uid, grid, _map.CoordinatesToTile(uid, grid, target));
    }

    /// <summary>The whole footprint is valid or out of range based on its center.</summary>
    public bool InRange(MapCoordinates origin, EntityCoordinates center, float range)
    {
        var target = _transform.ToMapCoordinates(center);
        return origin.MapId == target.MapId && Vector2.DistanceSquared(origin.Position, target.Position) <= range * range;
    }

    /// <summary>Sample the center and corners in the target frame, then trace each ray in world space.</summary>
    public bool CanSee(EntityUid xeno, EntityCoordinates center, float range, bool mine)
    {
        var origin = _transform.GetMapCoordinates(xeno);
        foreach (var offset in Samples)
        {
            var point = _transform.ToMapCoordinates(center.Offset(offset));
            if (mine
                ? _interaction.InRangeUnobstructed(origin, point, range, CollisionGroup.InteractImpassable,
                    e => e == xeno || !Transform(e).Anchored)
                : _examine.InRangeUnOccluded(xeno, point, range))
                return true;
        }

        return false;
    }

    /// <summary>Step perpendicular to the shot in the target's local axes.</summary>
    public Vector2i TrapStep(MapCoordinates origin, EntityCoordinates center)
    {
        var direction = center.Position - _transform.ToCoordinates(center.EntityId, origin).Position;
        if (direction.LengthSquared() < 0.0001f)
            return new Vector2i(1, 0);

        direction = Vector2.Normalize(direction);
        return new Vector2i((int) MathF.Round(-direction.Y), (int) MathF.Round(direction.X));
    }
}
