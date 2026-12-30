using Robust.Shared.Map;

namespace Content.Server.NPC.Pathfinding;

/// <summary>Tells ground with no navmesh yet from ground with no way across it.</summary>
public sealed partial class PathfindingSystem
{
    /// <summary>
    /// Whether the point has no navmesh node because its chunk is still to be built, as on a grid just made. A path to
    /// or from it fails until then, which says nothing of the way there.
    /// </summary>
    public bool WgAwaitsNavmesh(EntityCoordinates coordinates)
    {
        return _transform.GetGrid(coordinates) is { } grid
            && TryComp<GridPathfindingComponent>(grid, out var comp)
            && comp.DirtyChunks.Contains(GetOrigin(coordinates, grid))
            && GetPoly(coordinates) == null;
    }
}
