using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>The cheaper navmesh rebuild makes the mesh the full one does, and only what can block a path sets one off.</summary>
[TestFixture]
[TestOf(typeof(PathfindingSystem))]
public sealed class WGNavmeshBuildTest
{
    private const int Width = 24;
    private const int Height = 16;

    /// <summary>Lays a floor over chunks (0..2, 0..1) with walls and doors across their edges.</summary>
    private static void BuildRoom(IEntityManager entMan, SharedMapSystem maps, Entity<MapGridComponent> grid, Tile tile)
    {
        for (var x = 0; x < Width; x++)
        for (var y = 0; y < Height; y++)
        {
            // Leave a hole in the floor.
            if (x is >= 18 and < 20 && y is >= 10 and < 12)
                continue;

            maps.SetTile(grid, grid, new Vector2i(x, y), tile);
        }

        void Spawn(string proto, float x, float y, double degrees = 0)
        {
            var uid = entMan.SpawnAttachedTo(proto, new EntityCoordinates(grid, x, y));
            entMan.System<SharedTransformSystem>().SetLocalRotation(uid, Angle.FromDegrees(degrees));
        }

        Spawn("WallSolid", 7.5f, 7.5f);
        Spawn("WallSolid", 8.5f, 7.5f);
        Spawn("WallSolid", 7.5f, 8.5f);
        Spawn("WallSolid", 15.5f, 0.5f);
        Spawn("Airlock", 16.5f, 3.5f);
        Spawn("Railing", 4.5f, 4.5f);
        Spawn("Railing", 8.5f, 4.5f, 90);
        Spawn("WindowDirectional", 15.5f, 8.5f, 180);
        Spawn("Table", 2.5f, 12.5f);
        Spawn("CrateGenericSteel", 12.3f, 12.6f);
        Spawn("CrateGenericSteel", 15.9f, 13.1f);
    }

    /// <summary>Every polygon of a grid's navmesh and every polygon it links to, in a fixed order.</summary>
    private static List<string> Snapshot(GridPathfindingComponent comp)
    {
        var lines = new List<string>();
        foreach (var (origin, chunk) in comp.Chunks)
        {
            for (var i = 0; i < chunk.Polygons.Length; i++)
            {
                foreach (var poly in chunk.Polygons[i])
                {
                    var links = poly.HasNeighbors
                        ? string.Join(" ", poly.Neighbors.Select(n => $"{n.Box}").OrderBy(s => s))
                        : "none";
                    lines.Add($"{origin} {i} {poly.Box} {poly.Data.Flags} {poly.Data.CollisionLayer} {poly.Data.CollisionMask} {poly.Data.Damage} links {links}");
                }
            }
        }

        lines.Sort();
        return lines;
    }

    private static void Rebuild(PathfindingSystem pathfinding, EntityUid grid, GridPathfindingComponent comp)
    {
        foreach (var origin in comp.Chunks.Keys.ToList())
        {
            pathfinding.WgEvictChunk(grid, origin);
        }
    }

    /// <summary>A chunk built from one lookup is the chunk built from a lookup a tile.</summary>
    [Test]
    public async Task OneLookupBuildsTheSameMesh()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var pathfinding = server.System<PathfindingSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        GridPathfindingComponent comp = default!;

        await server.WaitPost(() =>
        {
            comp = server.EntMan.GetComponent<GridPathfindingComponent>(grid);
            server.CfgMan.SetCVar(WGPathfindingBuildCVars.ChunkLookup, false);
            BuildRoom(server.EntMan, server.System<SharedMapSystem>(), map.Grid, map.Tile.Tile);
        });
        await pair.RunTicksSync(60);

        await server.WaitPost(() => Rebuild(pathfinding, grid, comp));
        await pair.RunTicksSync(30);

        var byTile = new List<string>();
        await server.WaitPost(() =>
        {
            byTile = Snapshot(comp);
            server.CfgMan.SetCVar(WGPathfindingBuildCVars.ChunkLookup, true);
            Rebuild(pathfinding, grid, comp);
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(byTile, Has.Count.GreaterThan(Width * Height / 2), "The room wasn't meshed.");
            Assert.That(Snapshot(comp), Is.EqualTo(byTile));
            server.CfgMan.SetCVar(WGPathfindingBuildCVars.ChunkLookup, WGPathfindingBuildCVars.ChunkLookup.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Linking again only the tiles that changed leaves the links that building everything afresh makes.</summary>
    [Test]
    public async Task ChangedTilesAreLinkedAgain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var pathfinding = server.System<PathfindingSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        GridPathfindingComponent comp = default!;
        EntityUid inside = default;
        EntityUid edge = default;

        await server.WaitPost(() =>
        {
            comp = entMan.GetComponent<GridPathfindingComponent>(grid);
            BuildRoom(entMan, server.System<SharedMapSystem>(), map.Grid, map.Tile.Tile);
            inside = entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 3.5f, 3.5f));
            edge = entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 8.5f, 2.5f));
        });
        await pair.RunTicksSync(60);

        // Walls come and go in the middle of a chunk and on the edge of one.
        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(inside);
            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 7.5f, 1.5f));
            entMan.SpawnAttachedTo("Railing", new EntityCoordinates(grid, 10.5f, 10.5f));
        });
        await pair.RunTicksSync(60);

        await server.WaitPost(() => entMan.DeleteEntity(edge));
        await pair.RunTicksSync(60);

        var changed = new List<string>();
        await server.WaitPost(() =>
        {
            changed = Snapshot(comp);
            Rebuild(pathfinding, grid, comp);
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(changed, Has.Count.GreaterThan(Width * Height / 2), "The room wasn't meshed.");
            Assert.That(Snapshot(comp), Is.EqualTo(changed));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A mesh built over several ticks is the one built at once, and a path asked for meanwhile waits for it.</summary>
    [Test]
    public async Task SlicedBuildMakesTheSameMesh()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var pathfinding = server.System<PathfindingSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        GridPathfindingComponent comp = default!;

        await server.WaitPost(() =>
        {
            comp = server.EntMan.GetComponent<GridPathfindingComponent>(grid);
            BuildRoom(server.EntMan, server.System<SharedMapSystem>(), map.Grid, map.Tile.Tile);
        });
        await pair.RunTicksSync(60);

        var whole = new List<string>();
        Task<PathResultEvent> path = null;
        await server.WaitPost(() =>
        {
            whole = Snapshot(comp);
            server.CfgMan.SetCVar(WGPathfindingSliceCVars.GridChunkBudget, 1);
            Rebuild(pathfinding, grid, comp);
            path = pathfinding.GetPath(new EntityCoordinates(grid, 1.5f, 1.5f), new EntityCoordinates(grid, 22.5f, 1.5f), 0.5f,
                (int) CollisionGroup.MobLayer, (int) CollisionGroup.MobMask, CancellationToken.None);
        });
        var left = comp.DirtyChunks.Count;
        Assert.That(left, Is.GreaterThan(4), "The room is too small to slice.");

        await pair.RunTicksSync(1);
        Assert.That(comp.DirtyChunks, Has.Count.EqualTo(left - 1), "A tick doesn't build its budget of chunks.");
        Assert.That(path.IsCompleted, Is.False, "A path is answered from half a mesh.");

        // A change to the grid meanwhile doesn't put the rest off.
        await server.WaitPost(() => server.EntMan.SpawnAttachedTo("Table", new EntityCoordinates(grid, 20.5f, 5.5f)));
        await pair.RunTicksSync(left + 5);
        Assert.That(comp.DirtyChunks, Is.Empty, "The build stopped part of the way.");
        Assert.That(path.IsCompleted, "The path is never answered.");
        Assert.That((await path).Result, Is.EqualTo(PathResult.Path));

        var sliced = new List<string>();
        await server.WaitPost(() =>
        {
            sliced = Snapshot(comp);
            server.CfgMan.SetCVar(WGPathfindingSliceCVars.GridChunkBudget, 0);
            Rebuild(pathfinding, grid, comp);
        });
        await pair.RunTicksSync(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(comp.DirtyChunks, Is.Empty, "With the budget off the mesh isn't built at once.");
            Assert.That(whole, Has.Count.GreaterThan(Width * Height / 2), "The room wasn't meshed.");
            Assert.That(sliced, Is.EqualTo(Snapshot(comp)));
            server.CfgMan.SetCVar(WGPathfindingSliceCVars.GridChunkBudget, WGPathfindingSliceCVars.GridChunkBudget.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With next to no time a tick, two grids are still built, a few chunks a tick, into the mesh one build makes.</summary>
    [Test]
    public async Task TimeBudgetMakesTheSameMesh()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var pathfinding = server.System<PathfindingSystem>();
        var map = await pair.CreateTestMap();
        var rooms = new List<(EntityUid Grid, GridPathfindingComponent Comp)>();

        await server.WaitPost(() =>
        {
            BuildRoom(server.EntMan, maps, map.Grid, map.Tile.Tile);
            var second = maps.CreateGridEntity(map.MapId);
            server.System<SharedTransformSystem>().SetLocalPosition(second, new System.Numerics.Vector2(200f, 0f));
            BuildRoom(server.EntMan, maps, second, map.Tile.Tile);
            foreach (var grid in new[] { map.Grid.Owner, second.Owner })
            {
                rooms.Add((grid, server.EntMan.GetComponent<GridPathfindingComponent>(grid)));
            }
        });
        await pair.RunTicksSync(60);

        var whole = new List<List<string>>();
        await server.WaitPost(() =>
        {
            whole = rooms.Select(room => Snapshot(room.Comp)).ToList();
            server.CfgMan.SetCVar(WGPathfindingBuildTimeCVars.BuildBudgetMs, 0.0001f);
            foreach (var (grid, comp) in rooms)
            {
                Rebuild(pathfinding, grid, comp);
            }
        });
        var left = rooms.Sum(room => room.Comp.DirtyChunks.Count);
        await pair.RunTicksSync(1);
        var after = rooms.Sum(room => room.Comp.DirtyChunks.Count);
        Assert.That(after, Is.LessThan(left).And.GreaterThan(0), "A tick with no time left builds nothing, or everything.");

        await pair.RunTicksSync(left + 5);
        await server.WaitAssertion(() =>
        {
            Assert.That(rooms.Sum(room => room.Comp.DirtyChunks.Count), Is.Zero, "The build stopped part of the way.");
            Assert.That(rooms.Select(room => Snapshot(room.Comp)).ToList(), Is.EqualTo(whole));
            server.CfgMan.SetCVar(WGPathfindingBuildTimeCVars.BuildBudgetMs, 0f);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// While a grid is built over several ticks, a path that crosses it from one docked grid to another waits for it, and
    /// a queue of paths on it holds up neither one on another grid nor one between two grids docked elsewhere.
    /// </summary>
    [Test]
    public async Task SlicedGridHoldsOnlyPathsThatNeedIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var pathfinding = server.System<PathfindingSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        GridPathfindingComponent comp = default!;
        EntityUid left = default;
        EntityUid right = default;
        EntityUid farLeft = default;
        EntityUid farRight = default;

        EntityUid Annex(float x)
        {
            var annex = maps.CreateGridEntity(map.MapId);
            for (var tileX = 0; tileX < 4; tileX++)
            for (var tileY = 0; tileY < 4; tileY++)
            {
                maps.SetTile(annex, annex, new Vector2i(tileX, tileY), map.Tile.Tile);
            }

            xforms.SetLocalPosition(annex, new System.Numerics.Vector2(x, 0f));
            return annex;
        }

        Task<PathResultEvent> Path(EntityUid from, float fromX, EntityUid to, float toX)
        {
            return pathfinding.GetPath(new EntityCoordinates(from, fromX, 1.5f), new EntityCoordinates(to, toX, 1.5f), 0.5f,
                (int) CollisionGroup.MobLayer, (int) CollisionGroup.MobMask, CancellationToken.None);
        }

        await server.WaitAssertion(() =>
        {
            comp = server.EntMan.GetComponent<GridPathfindingComponent>(grid);
            BuildRoom(server.EntMan, maps, map.Grid, map.Tile.Tile);
            left = Annex(-5f);
            right = Annex(Width + 1f);
            farLeft = Annex(100f);
            farRight = Annex(105f);
            Assert.That(pathfinding.TryCreatePortal(new EntityCoordinates(farLeft, 3.5f, 1.5f), new EntityCoordinates(farRight, 0.5f, 1.5f), out _));
        });
        await pair.RunTicksSync(60);

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGPathfindingSliceCVars.GridChunkBudget, 1);
            Rebuild(pathfinding, grid, comp);
        });
        await pair.RunTicksSync(1);

        Task<PathResultEvent> across = null;
        Task<PathResultEvent> elsewhere = null;
        Task<PathResultEvent> joined = null;
        var queue = new List<Task<PathResultEvent>>();
        await server.WaitAssertion(() =>
        {
            // Freeing a chunk forgets its portals, so the grids are joined after it.
            Assert.That(pathfinding.TryCreatePortal(new EntityCoordinates(left, 3.5f, 1.5f), new EntityCoordinates(grid, 0.5f, 1.5f), out _));
            Assert.That(pathfinding.TryCreatePortal(new EntityCoordinates(grid, Width - 0.5f, 1.5f), new EntityCoordinates(right, 0.5f, 1.5f), out _));
            // More than one tick takes.
            for (var i = 0; i < 300; i++)
            {
                queue.Add(Path(grid, 1.5f, grid, 3.5f));
            }

            across = Path(left, 0.5f, right, 3.5f);
            elsewhere = Path(left, 0.5f, left, 3.5f);
            joined = Path(farLeft, 0.5f, farRight, 3.5f);
        });
        var chunks = comp.DirtyChunks.Count;
        await pair.RunTicksSync(3);
        Assert.That(comp.DirtyChunks, Is.Not.Empty, "The build is over too soon to tell.");
        Assert.That(elsewhere.IsCompleted, "Paths on a grid being built hold up one on another grid.");
        Assert.That((await elsewhere).Result, Is.EqualTo(PathResult.Path));
        Assert.That(joined.IsCompleted, "A path between two docked grids waits for a grid that isn't docked to them.");
        Assert.That((await joined).Result, Is.EqualTo(PathResult.Path));
        Assert.That(queue.Any(path => path.IsCompleted), Is.False, "A path is answered from half a mesh.");
        Assert.That(across.IsCompleted, Is.False, "A path across a grid being built doesn't wait for it.");

        await pair.RunTicksSync(chunks + 60);
        Assert.That(across.IsCompleted, "The path across is never answered.");
        Assert.That((await across).Result, Is.EqualTo(PathResult.Path));
        Assert.That(queue.All(path => path.IsCompleted), "The queue is never answered.");

        await server.WaitPost(() => server.CfgMan.SetCVar(WGPathfindingSliceCVars.GridChunkBudget,
            WGPathfindingSliceCVars.GridChunkBudget.DefaultValue));
        await pair.CleanReturnAsync();
    }

    /// <summary>A grid with no NPC aboard is rebuilt late, and at once when a path is asked for on it.</summary>
    [Test]
    public async Task IdleGridWaitsUntilAskedFor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var pathfinding = server.System<PathfindingSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        Task<PathResultEvent> path = null;

        await server.WaitPost(() => BuildRoom(server.EntMan, server.System<SharedMapSystem>(), map.Grid, map.Tile.Tile));
        await pair.RunTicksSync(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.False, "The mesh hasn't settled.");
            server.CfgMan.SetCVar(WGPathfindingIdleCVars.IdleBuildSeconds, 5f);
            server.EntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 2.5f, 1.5f));
        });

        await pair.RunTicksSync(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.True, "A grid nobody walks on is rebuilt early.");
            path = pathfinding.GetPath(new EntityCoordinates(grid, 1.5f, 1.5f), new EntityCoordinates(grid, 3.5f, 1.5f), 0.5f,
                (int) CollisionGroup.MobLayer, (int) CollisionGroup.MobMask, CancellationToken.None);
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.False, "A path is looked for on a stale mesh.");
            Assert.That(path.IsCompleted, "The path is never answered.");
        });
        var found = await path;
        Assert.That(found.Result, Is.EqualTo(PathResult.Path));
        Assert.That(found.Path.Any(poly => poly.Box.Contains(new System.Numerics.Vector2(2.5f, 1.5f))), Is.False,
            "The path goes through the new wall.");

        // Asked for ten seconds ago, it is idle again, and is rebuilt once it has been left alone for five.
        await pair.RunSeconds(11);
        await server.WaitPost(() => server.EntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 5.5f, 1.5f)));
        await pair.RunSeconds(3);
        Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.True);
        await pair.RunSeconds(4);
        Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.False, "An idle grid is never rebuilt.");

        await server.WaitPost(() => server.CfgMan.SetCVar(WGPathfindingIdleCVars.IdleBuildSeconds, 0f));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A path that stays on its grid wakes a joined grid it can pass through and not one that is a dead end, which only a
    /// random walk wakes.
    /// </summary>
    [Test]
    public async Task JoinedGridsWakeOnlyForPathsThatCanUseThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var pathfinding = server.System<PathfindingSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        EntityUid through = default;
        EntityUid deadEnd = default;
        EntityUid walker = default;

        EntityUid Annex(float x)
        {
            var annex = maps.CreateGridEntity(map.MapId);
            for (var tileX = 0; tileX < 4; tileX++)
            for (var tileY = 0; tileY < 4; tileY++)
            {
                maps.SetTile(annex, annex, new Vector2i(tileX, tileY), map.Tile.Tile);
            }

            server.System<SharedTransformSystem>().SetLocalPosition(annex, new System.Numerics.Vector2(x, 0f));
            return annex;
        }

        await server.WaitAssertion(() =>
        {
            BuildRoom(entMan, maps, map.Grid, map.Tile.Tile);
            through = Annex(-5f);
            deadEnd = Annex(Width + 1f);
            walker = entMan.SpawnAttachedTo(null, new EntityCoordinates(grid, 1.5f, 1.5f));
            Assert.That(pathfinding.TryCreatePortal(new EntityCoordinates(through, 3.5f, 1.5f), new EntityCoordinates(grid, 0.5f, 1.5f), out _));
            Assert.That(pathfinding.TryCreatePortal(new EntityCoordinates(through, 3.5f, 3.5f), new EntityCoordinates(grid, 0.5f, 3.5f), out _));
            Assert.That(pathfinding.TryCreatePortal(new EntityCoordinates(deadEnd, 0.5f, 1.5f), new EntityCoordinates(grid, Width - 0.5f, 1.5f), out _));
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(pathfinding.WgIsDirty(through, Vector2i.Zero), Is.False, "The mesh hasn't settled.");
            Assert.That(pathfinding.WgIsDirty(deadEnd, Vector2i.Zero), Is.False, "The mesh hasn't settled.");
            server.CfgMan.SetCVar(WGPathfindingIdleCVars.IdleBuildSeconds, 5f);
            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(through, 1.5f, 1.5f));
            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(deadEnd, 1.5f, 1.5f));
            _ = pathfinding.GetPath(new EntityCoordinates(grid, 1.5f, 1.5f), new EntityCoordinates(grid, 3.5f, 1.5f), 0.5f,
                (int) CollisionGroup.MobLayer, (int) CollisionGroup.MobMask, CancellationToken.None);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(pathfinding.WgIsDirty(through, Vector2i.Zero), Is.False, "A path can go through a grid with a stale mesh.");
            Assert.That(pathfinding.WgIsDirty(deadEnd, Vector2i.Zero), Is.True, "A path wakes a grid it has no use for.");
            _ = pathfinding.GetRandomPath(walker, 10f, CancellationToken.None);
        });
        await pair.RunTicksSync(3);
        Assert.That(pathfinding.WgIsDirty(deadEnd, Vector2i.Zero), Is.False, "A random walk can come to a grid with a stale mesh.");

        await server.WaitPost(() => server.CfgMan.SetCVar(WGPathfindingIdleCVars.IdleBuildSeconds, 0f));
        await pair.CleanReturnAsync();
    }

    /// <summary>An item or a bullet leaves the mesh alone; a wall rebuilds its chunk as it appears and as it goes.</summary>
    [Test]
    public async Task OnlyWhatBlocksRebuilds()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var pathfinding = server.System<PathfindingSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var at = new EntityCoordinates(grid, 0.5f, 0.5f);
        EntityUid wall = default;

        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.False, "The mesh hasn't settled.");

            foreach (var proto in new[] { "Crowbar", "BulletMinigun", "CartridgeMinigun", "Paper" })
            {
                var loose = entMan.SpawnAttachedTo(proto, at);
                Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.False, $"Spawning {proto} rebuilds the mesh.");
                entMan.DeleteEntity(loose);
                Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.False, $"Deleting {proto} rebuilds the mesh.");
            }

            wall = entMan.SpawnAttachedTo("WallSolid", at);
            Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.True, "A new wall doesn't rebuild the mesh.");
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.False);
            entMan.DeleteEntity(wall);
            Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.True, "A wall that goes doesn't rebuild the mesh.");
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGPathfindingBuildCVars.SkipLoose, false);
            entMan.SpawnAttachedTo("Crowbar", at);
            Assert.That(pathfinding.WgIsDirty(grid, Vector2i.Zero), Is.True, "With the cvar off an item rebuilds the mesh.");
            server.CfgMan.SetCVar(WGPathfindingBuildCVars.SkipLoose, WGPathfindingBuildCVars.SkipLoose.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }
}
