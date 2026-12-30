using System.Threading.Tasks;
using Content.Shared._WG.Performance;
using Content.Shared.NPC;
using Content.Shared.Security.Components;
using Prometheus;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server.NPC.Pathfinding;

/// <summary>Server cvars for rebuilding the navmesh.</summary>
[CVarDefs]
public sealed class WGPathfindingBuildCVars
{
    /// <summary>
    /// Whether a body that can't block a path, such as an item or a bullet, leaves the navmesh alone when it appears, goes
    /// or is picked up. Off rebuilds the chunk it is in, as upstream does.
    /// </summary>
    public static readonly CVarDef<bool> SkipLoose =
        CVarDef.Create("wg.pathfinding.skip_loose", true, CVar.SERVERONLY);

    /// <summary>Whether a navmesh chunk is built from one entity lookup. Off does one for each of its 64 tiles, as upstream does.</summary>
    public static readonly CVarDef<bool> ChunkLookup =
        CVarDef.Create("wg.pathfinding.chunk_lookup", true, CVar.SERVERONLY);
}

/// <summary>Rebuilds fewer navmesh chunks, and does less to rebuild each.</summary>
public sealed partial class PathfindingSystem
{
    private static readonly Counter WgChunksBuilt = Metrics.CreateCounter(
        "wg_pathfinding_chunks_built_total",
        "Navmesh chunks built or rebuilt");

    [ThreadStatic]
    private static WgChunkScratch? _wgChunkScratch;

    private bool _wgSkipLoose;
    private bool _wgChunkLookup;

    private void WgInitializeBuild()
    {
        Subs.CVar(_wgCfg, WGPathfindingBuildCVars.SkipLoose, value => _wgSkipLoose = value, true);
        Subs.CVar(_wgCfg, WGPathfindingBuildCVars.ChunkLookup, value => _wgChunkLookup = value, true);
        Subs.CVar(_wgCfg, WGPathfindingSliceCVars.GridChunkBudget, value => _wgGridBudget = value, true);
        WgInitializeBuildTime();
        SubscribeLocalEvent<GridPathfindingComponent, MapInitEvent>(WgOnGridMapInit);
    }

    /// <summary>
    /// Marks every chunk with a tile for building when the map of a grid that is its own map initializes. Such a grid
    /// has no bounds, so its open floor with nothing anchored on it was never built. Planet layers build their own.
    /// </summary>
    private void WgOnGridMapInit(Entity<GridPathfindingComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<MapGridComponent>(ent, out var grid)
            || grid.LocalAABB.Width > 0f
            || grid.LocalAABB.Height > 0f
            || WgOnPlanet(ent))
            return;

        var chunks = new HashSet<Vector2i>();
        var tiles = _maps.GetAllTiles(ent, grid);
        while (tiles.MoveNext(out var tile))
        {
            var local = _maps.GridTileToLocal(ent, grid, tile.Value.GridIndices);
            if (chunks.Add(GetOrigin(local.Position)))
                DirtyChunk(ent, local);
        }
    }

    /// <summary>Whether a body can't block a path, so nothing that happens to it changes the navmesh.</summary>
    // BuildBreadcrumbs reads only bodies that pass IsBodyRelevant, so this is that test, erring towards a rebuild.
    private bool WgNeverBlocks(EntityUid uid, PhysicsComponent body)
    {
        // A deployable barrier is anchored while still soft and hardened after, with no event for it.
        // A hazard such as lava blocks nothing, but Numob's hazard flag on its tile has to follow it.
        if (!_wgSkipLoose || HasComp<DeployableBarrierComponent>(uid) || _wgHazard.IsHazardEntity(uid))
            return false;

        if (_fixturesQuery.TryGetComponent(uid, out var fixtures) && fixtures.FixtureCount > 0)
            return !IsBodyRelevant(fixtures);

        // One that has just lost its fixtures may have blocked with them; one being made or deleted has not.
        return (WgBeingMade(body) || TerminatingOrDeleted(uid))
            && (!body.Hard
                || (body.CollisionMask & PathfindingCollisionLayer) == 0x0
                && (body.CollisionLayer & PathfindingCollisionMask) == 0x0);
    }

    /// <summary>Whether a body is still initializing; its Initialized is already true then.</summary>
    private static bool WgBeingMade(PhysicsComponent body) => body.LifeStage < ComponentLifeStage.Initialized;

    /// <summary>The grid something stood on before a move that changed its parent, if that grid is staying.</summary>
    private EntityUid? WgGridLeft(EntityUid oldParent)
    {
        return _gridQuery.HasComponent(oldParent) && !TerminatingOrDeleted(oldParent) ? oldParent : null;
    }

    /// <summary>Runs a step over each chunk, on this thread when there is only one.</summary>
    private static void WgFor(int count, ParallelOptions options, Action<int> step)
    {
        if (count == 1)
            step(0);
        else
            Parallel.For(0, count, options, step);
    }

    /// <summary>
    /// The entities that may block each tile of a chunk, or null to look them up a tile at a time. Good until this thread
    /// builds its next chunk.
    /// </summary>
    private List<EntityUid>[]? WgGatherTiles(GridPathfindingChunk chunk, Entity<MapGridComponent> grid)
    {
        if (!_wgChunkLookup)
            return null;

        var scratch = _wgChunkScratch ??= new WgChunkScratch();
        foreach (var tile in scratch.Tiles)
        {
            tile.Clear();
        }

        var origin = chunk.Origin * ChunkSize;
        var box = new Box2(origin, origin + new Vector2i(ChunkSize, ChunkSize));
        _lookup.GetLocalEntitiesIntersecting(grid.Owner, box, scratch.Found,
            LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Approximate);

        Array.Clear(scratch.Hazards);
        foreach (var ent in scratch.Found)
        {
            // A hazard such as lava has no hard fixture, so it is noted here and never reaches the tile lists.
            var blocks = _fixturesQuery.TryGetComponent(ent, out var fixtures) && IsBodyRelevant(fixtures);
            var hazard = _wgHazard.IsHazardEntity(ent);
            if (!blocks && !hazard)
                continue;

            var xform = _xformQuery.GetComponent(ent);
            if (xform.ParentUid != grid.Owner)
                continue;

            if (!blocks)
            {
                var on = _maps.LocalToTile(grid.Owner, grid.Comp, xform.Coordinates) - origin;
                if (xform.Anchored && on.X is >= 0 and < ChunkSize && on.Y is >= 0 and < ChunkSize)
                    scratch.Hazards[GetIndex(on.X, on.Y)] = true;

                continue;
            }

            if (WgCoversTiles(ent))
            {
                foreach (var tile in scratch.Tiles)
                {
                    tile.Add(ent);
                }

                continue;
            }

            var at = _maps.LocalToTile(grid.Owner, grid.Comp, xform.Coordinates) - origin;
            if (at.X is >= 0 and < ChunkSize && at.Y is >= 0 and < ChunkSize)
            {
                scratch.Tiles[GetIndex(at.X, at.Y)].Add(ent);
                if (hazard && xform.Anchored)
                    scratch.Hazards[GetIndex(at.X, at.Y)] = true;
            }
        }

        scratch.Found.ClearAndTrim();
        return scratch.Tiles;
    }

    /// <summary>Whether every point of a tile is alike, which makes it one polygon.</summary>
    private static bool WgIsUniform(PathfindingBreadcrumb[,] points, int x, int y)
    {
        var first = points[x * SubStep, y * SubStep].Data;
        for (var subX = 0; subX < SubStep; subX++)
        for (var subY = 0; subY < SubStep; subY++)
        {
            if (!points[x * SubStep + subX, y * SubStep + subY].Data.Equals(first))
                return false;
        }

        return true;
    }

    /// <summary>Keeps a uniform tile's polygon rather than make an identical one; false if the tile has changed.</summary>
    private static bool WgKeepTile(GridPathfindingChunk chunk, int index, PathfindingData data)
    {
        var polys = chunk.Polygons[index];
        if (polys.Count != 1 || !polys[0].Data.Equals(data))
            return false;

        chunk.BufferPolygons[index].Add(polys[0]);
        return true;
    }

    /// <summary>One thread's working sets for building a chunk.</summary>
    private sealed class WgChunkScratch
    {
        public readonly HashSet<EntityUid> Found = new();
        public readonly List<EntityUid>[] Tiles = new List<EntityUid>[ChunkSize * ChunkSize];

        /// <summary>Which tiles hold an anchored hazard, for the Numob hazard flag.</summary>
        public readonly bool[] Hazards = new bool[ChunkSize * ChunkSize];

        public WgChunkScratch()
        {
            for (var i = 0; i < Tiles.Length; i++)
            {
                Tiles[i] = new List<EntityUid>();
            }
        }
    }
}
