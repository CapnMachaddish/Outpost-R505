using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;

namespace Content.Shared.Silicons.StationAi;

public sealed partial class StationAiVisionSystem
{
    private List<Entity<MapGridComponent>> _wgGrids = new();
    private readonly HashSet<Entity<OccluderComponent>> _wgWalls = new();

    /// <summary>
    /// Marks the tiles of a grid that lie under the walls and shut doors of other ships, such as a docked one. It asks
    /// each ship within the bounds once, and nothing where there is none. A planet's own ground isn't a ship.
    /// </summary>
    private void WGAddOtherWalls(Entity<BroadphaseComponent, MapGridComponent> grid, Box2 localBounds)
    {
        var mapId = Transform(grid.Owner).MapID;
        if (mapId == MapId.Nullspace)
            return;

        var worldBounds = _xforms.GetWorldMatrix(grid.Owner).TransformBox(localBounds);
        _wgGrids.Clear();
        _maps.FindGridsIntersecting(mapId, worldBounds, ref _wgGrids, approx: true, includeMap: false);

        foreach (var other in _wgGrids)
        {
            if (other.Owner == grid.Owner)
                continue;

            _wgWalls.Clear();
            _lookup.GetLocalEntitiesIntersecting(other.Owner,
                _xforms.GetInvWorldMatrix(other.Owner).TransformBox(worldBounds),
                _wgWalls,
                flags: LookupFlags.Static | LookupFlags.Approximate);

            foreach (var wall in _wgWalls)
            {
                if (!wall.Comp.Enabled)
                    continue;

                var local = _maps.WorldToLocal(grid.Owner, grid.Comp2, _xforms.GetWorldPosition(wall.Owner)) / grid.Comp2.TileSize;
                _opaque.Add(new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y)));
            }
        }
    }
}
