using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Numob;

public sealed partial class NumobSystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>
    /// A free tile next to the target from which a hand reaches it, nearest <paramref name="near"/>: the side a player
    /// walks round to when the target sits behind a window or furniture. False when no side reaches it. Changes
    /// nothing, so planning may call it. <paramref name="orthogonal"/> leaves the corner tiles out, for a target
    /// measured centre to centre, which a corner would put out of reach. <paramref name="facing"/>, a grid direction,
    /// leaves out the tiles behind the target, as the far side of the wall a cabinet hangs on.
    /// </summary>
    public bool TryFindStand(EntityUid target, MapCoordinates near, out EntityCoordinates stand, bool orthogonal = false,
        Vector2i? facing = null)
    {
        stand = default;
        var xform = Transform(target);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var origin = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var best = float.MaxValue;
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                var tile = origin + new Vector2i(dx, dy);
                if (dx == 0 && dy == 0
                    || orthogonal && dx != 0 && dy != 0
                    || facing is { } front && dx * front.X + dy * front.Y < 0
                    || !_map.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty
                    || _turf.IsTileBlocked(gridUid, tile, CollisionGroup.MobMask, grid))
                    continue;

                var at = _map.GridTileToLocal(gridUid, grid, tile);
                var map = _transform.ToMapCoordinates(at);
                if (map.MapId != near.MapId || !_interaction.InRangeUnobstructed(map, target))
                    continue;

                var distance = (map.Position - near.Position).LengthSquared();
                if (distance >= best)
                    continue;

                best = distance;
                stand = at;
            }
        }

        return best < float.MaxValue;
    }
}
