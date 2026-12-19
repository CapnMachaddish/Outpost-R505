using System.Collections.Generic;
using System.Linq;
using Content.Server.NPC.Pathfinding;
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
