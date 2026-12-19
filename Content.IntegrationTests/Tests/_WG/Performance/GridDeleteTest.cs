#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.Performance;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.CCVar;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// A grid queued with the grid deleter leaves its map the same tick, its contents go over the ticks after under the
/// budget, and the grid itself goes last.
/// </summary>
[TestFixture]
[TestOf(typeof(WGGridDeleteSystem))]
public sealed class GridDeleteTest
{
    [Test]
    public async Task GridLeavesAtOnceAndEmptiesOverTicks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var deleter = server.System<WGGridDeleteSystem>();
        var testMap = await pair.CreateTestMap();

        var grid = EntityUid.Invalid;
        var children = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            // A budget so small that a tick never empties the grid, to see the slicing.
            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, 0.001f);

            var gridEnt = maps.CreateGridEntity(testMap.MapId);
            grid = gridEnt.Owner;
            for (var x = 0; x < 8; x++)
            {
                for (var y = 0; y < 8; y++)
                {
                    maps.SetTile(grid, gridEnt.Comp, new Vector2i(x, y), new Tile(1));
                    children.Add(entMan.SpawnAttachedTo(null, new EntityCoordinates(grid, x + 0.5f, y + 0.5f)));
                }
            }

            deleter.QueueDel(grid);

            Assert.That(entMan.EntityExists(grid), "the grid itself must outlive the queueing tick");
            Assert.That(entMan.GetComponent<TransformComponent>(grid).MapUid, Is.Not.EqualTo(testMap.MapUid),
                "the grid should leave its map at once");
            Assert.That(deleter.Pending, Is.EqualTo(1));
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var alive = children.FindAll(entMan.EntityExists).Count;
            Assert.That(alive, Is.GreaterThan(0), "a tiny budget should leave children for later ticks");
            Assert.That(alive, Is.LessThan(children.Count), "the first tick should still delete some children");
            Assert.That(entMan.EntityExists(grid), "the grid goes only once it is empty");
        });

        await server.WaitRunTicks(120);
        await server.WaitAssertion(() =>
        {
            Assert.That(children.FindAll(entMan.EntityExists), Is.Empty, "children left after the budget had 120 ticks");
            Assert.That(entMan.EntityExists(grid), Is.False, "the emptied grid was not deleted");
            Assert.That(deleter.Pending, Is.EqualTo(0));
            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, PerformanceCVars.GridDeleteBudgetMs.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Neither a ghost aboard nor the ghost of a body deleted with the hull keeps the hull from going.</summary>
    [Test]
    public async Task GhostsAboardDontHoldUpTheQueue()
    {
        // A mind makes no ghost before the round starts, so this needs a real round.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var deleter = server.System<WGGridDeleteSystem>();
        var minds = server.System<SharedMindSystem>();
        var testMap = await pair.CreateTestMap();

        var first = EntityUid.Invalid;
        var second = EntityUid.Invalid;
        var ghost = EntityUid.Invalid;
        var body = EntityUid.Invalid;
        var bodyMind = EntityUid.Invalid;
        var ghostMind = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, 2f);
            first = MakeHull(new Vector2(200f, 200f));
            second = MakeHull(new Vector2(400f, 400f));

            // Neither mind has a player connected, as when someone leaves while aboard.
            ghost = entMan.SpawnAttachedTo(GameTicker.ObserverPrototypeName, new EntityCoordinates(first, new Vector2(1.5f, 1.5f)));
            ghostMind = minds.CreateMind(null, "Ghost aboard");
            minds.TransferTo(ghostMind, ghost);

            body = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(first, new Vector2(2.5f, 2.5f)));
            bodyMind = minds.CreateMind(null, "Body aboard");
            minds.TransferTo(bodyMind, body);

            deleter.QueueDel(first);
            deleter.QueueDel(second);

            Assert.That(entMan.GetComponent<TransformComponent>(ghost).MapUid, Is.EqualTo(testMap.MapUid),
                "the ghost should stay behind when the hull leaves");
        });

        await server.WaitRunTicks(20);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.EntityExists(first), Is.False, "the hull with a ghost aboard was never emptied");
                Assert.That(entMan.EntityExists(second), Is.False, "the hull behind it was held up");
                Assert.That(entMan.EntityExists(body), Is.False, "the body goes with its hull");
                Assert.That(entMan.EntityExists(ghost), "the ghost should outlive the hull");
                Assert.That(deleter.Pending, Is.EqualTo(0));
            });

            Assert.That(entMan.GetComponent<MindComponent>(bodyMind).OwnedEntity, Is.Not.Null, "the body's mind should have a ghost");
            var respawned = entMan.GetComponent<MindComponent>(bodyMind).OwnedEntity!.Value;
            var respawnedMap = entMan.GetComponent<TransformComponent>(respawned).MapUid;
            Assert.That(respawnedMap, Is.Not.Null);
            Assert.That(deleter.IsGraveyard(respawnedMap!.Value), Is.False, "the body's ghost was put on a doomed hull");

            // Minds go first, so deleting their ghosts makes no new ones for the next test.
            entMan.DeleteEntity(ghostMind);
            entMan.DeleteEntity(bodyMind);
            entMan.DeleteEntity(ghost);
            entMan.DeleteEntity(respawned);

            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, PerformanceCVars.GridDeleteBudgetMs.DefaultValue);
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid MakeHull(Vector2 at)
        {
            var hull = maps.CreateGridEntity(testMap.MapId);
            server.System<SharedTransformSystem>().SetWorldPosition(hull.Owner, at);
            for (var x = 0; x < 4; x++)
            {
                for (var y = 0; y < 4; y++)
                {
                    maps.SetTile(hull.Owner, hull.Comp, new Vector2i(x, y), new Tile(1));
                    entMan.SpawnAttachedTo(null, new EntityCoordinates(hull.Owner, x + 0.5f, y + 0.5f));
                }
            }

            return hull.Owner;
        }
    }

    /// <summary>A ship docked to a doomed hull is let go at once, not when the hull's airlock is reached.</summary>
    [Test]
    public async Task DockedShipIsLetGoAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, 2f);
            var (hull, hullDock) = MakeDock(new Vector2(200f, 200f));
            var (ship, shipDock) = MakeDock(new Vector2(200f, 201f));
            server.System<DockingSystem>().Dock((hullDock, entMan.GetComponent<DockingComponent>(hullDock)),
                (shipDock, entMan.GetComponent<DockingComponent>(shipDock)));
            Assert.That(entMan.GetComponent<DockingComponent>(shipDock).DockedWith, Is.EqualTo(hullDock));

            server.System<WGGridDeleteSystem>().QueueDel(hull);
            Assert.That(entMan.EntityExists(hull), "the hull is emptied over the next ticks");
            Assert.That(entMan.GetComponent<DockingComponent>(shipDock).DockedWith, Is.Null, "the ship should be let go at once");
            entMan.DeleteEntity(ship);
        });

        await server.WaitRunTicks(5);
        await server.WaitPost(() =>
            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, PerformanceCVars.GridDeleteBudgetMs.DefaultValue));
        await pair.CleanReturnAsync();
        return;

        (EntityUid Grid, EntityUid Dock) MakeDock(Vector2 at)
        {
            var grid = maps.CreateGridEntity(testMap.MapId);
            server.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, at);
            maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(1));
            return (grid.Owner, entMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(grid.Owner, new Vector2(0.5f, 0.5f))));
        }
    }

    /// <summary>A grid something keeps spawning on is deleted whole instead of blocking the queue.</summary>
    [Test]
    public async Task GridThatStopsShrinkingIsDeletedWhole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var deleter = server.System<WGGridDeleteSystem>();
        var testMap = await pair.CreateTestMap();

        var grid = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, 0.001f);
            var gridEnt = maps.CreateGridEntity(testMap.MapId);
            grid = gridEnt.Owner;
            maps.SetTile(grid, gridEnt.Comp, Vector2i.Zero, new Tile(1));
            Refill();
            deleter.QueueDel(grid);
        });

        // Each tick takes one batch of 32 off, and 40 more arrive.
        for (var i = 0; i < 60 && deleter.Pending > 0; i++)
        {
            await server.WaitPost(Refill);
            await server.WaitRunTicks(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(grid), Is.False, "a grid that never shrinks should be deleted whole");
            Assert.That(deleter.Pending, Is.EqualTo(0));
            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, PerformanceCVars.GridDeleteBudgetMs.DefaultValue);
        });

        await pair.CleanReturnAsync();
        return;

        void Refill()
        {
            if (!entMan.EntityExists(grid))
                return;

            for (var i = 0; i < 40; i++)
            {
                entMan.SpawnAttachedTo(null, new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            }
        }
    }

    [Test]
    public async Task ZeroBudgetDeletesAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var deleter = server.System<WGGridDeleteSystem>();
        var testMap = await pair.CreateTestMap();

        var grid = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, 0f);
            var gridEnt = maps.CreateGridEntity(testMap.MapId);
            grid = gridEnt.Owner;
            maps.SetTile(grid, gridEnt.Comp, Vector2i.Zero, new Tile(1));
            entMan.SpawnAttachedTo(null, new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            deleter.QueueDel(grid);
            Assert.That(deleter.Pending, Is.EqualTo(0), "with no budget the engine's own queued deletion is used");
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(grid), Is.False);
            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, PerformanceCVars.GridDeleteBudgetMs.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }
}
