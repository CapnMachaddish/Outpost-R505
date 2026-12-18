using Content.Server._WG.Numob;
using Robust.Shared.Map.Components;

namespace Content.Server.NPC.Pathfinding;

/// <summary>Marks tiles with an anchored hazard, so paths that ask to avoid hazards go round them.</summary>
public sealed partial class PathfindingSystem
{
    [Dependency] private MobHazardSystem _wgHazard = default!;
    [Dependency] private MobPathCostSystem _wgPathCost = default!;

    /// <summary>Blackboard key that makes a mob's paths avoid hazard tiles.</summary>
    public const string WgAvoidHazardsKey = "NavAvoidHazards";

    /// <summary>Blackboard key that lets a mob's paths cross open space beside a grid.</summary>
    public const string WgSpaceKey = "NavSpace";

    /// <summary>Extra cost per open-space cell crossed, so a way indoors wins where there is one.</summary>
    private const float WgSpaceCost = 4f;

    /// <summary>Blackboard key that makes a mob's paths treat a shut blast door as a wall.</summary>
    public const string WgSealedDoorsKey = "NavSealedDoors";

    /// <summary>Extra cost per hazard tile crossed, so a route a few tiles longer wins.</summary>
    private const float WgHazardCost = 20f;

    /// <summary>Extra cost of a tile where allies died lately or that other mobs are about to walk.</summary>
    private float WgTileCost(PathPoly poly)
    {
        var centre = poly.Box.Center;
        return _wgPathCost.GetCost(poly.GraphUid,
            new Vector2i((int) MathF.Floor(centre.X), (int) MathF.Floor(centre.Y)));
    }

    /// <summary>Whether the chunk lookup this thread just ran found an anchored hazard on the tile.</summary>
    private bool WgChunkHazard(int x, int y)
    {
        return _wgChunkScratch!.Hazards[GetIndex(x, y)];
    }

    /// <summary>Whether an anchored hazard sits on the tile, for a build without the chunk lookup.</summary>
    private bool WgHazardTile(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _maps.GetAnchoredEntitiesEnumerator(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (_wgHazard.IsHazardEntity(uid.Value))
                return true;
        }

        return false;
    }
}
