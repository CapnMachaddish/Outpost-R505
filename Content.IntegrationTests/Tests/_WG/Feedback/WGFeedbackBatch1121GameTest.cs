#nullable enable
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.Performance;
using Content.Shared._Mono.CCVar;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Gameplay reports from the 2026-11-21 feedback export.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1121GameTest
{
    /// <summary>
    /// #1157: a handled solution state gives the component its own copy. Prediction used to write into the cached
    /// server state, so a re-predicted 5u fill stacked up to a full bottle for a moment.
    /// </summary>
    [Test]
    public async Task SolutionStateIsCopied()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var solutions = server.System<SharedSolutionContainerSystem>();
            var from = em.SpawnAttachedTo("Beaker", map.GridCoords);
            var to = em.SpawnAttachedTo("Beaker", map.GridCoords);
            Assert.That(solutions.TryGetSolution(from, "beaker", out var fromSoln), Is.True);
            Assert.That(solutions.TryGetSolution(to, "beaker", out var toSoln), Is.True);
            solutions.TryAddReagent(fromSoln!.Value, "Water", 5);

            var state = em.GetComponentState(em.EventBus, fromSoln.Value.Comp, null, GameTick.Zero);
            var stateSolution = (Solution) state!.GetType().GetField(nameof(SolutionComponent.Solution))!.GetValue(state)!;
            var handle = new ComponentHandleState(state, null);
            em.EventBus.RaiseComponentEvent(toSoln!.Value.Owner, toSoln.Value.Comp, ref handle);

            Assert.That(toSoln.Value.Comp.Solution, Is.Not.SameAs(stateSolution));
            Assert.That(toSoln.Value.Comp.Solution.Name, Is.EqualTo("beaker"));
            toSoln.Value.Comp.Solution.AddReagent("Water", 5);
            Assert.That(stateSolution.Volume.Int(), Is.EqualTo(5));

            em.DeleteEntity(from);
            em.DeleteEntity(to);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// #1164: the server centres a rider's view on their wheelchair and takes it back off when they leave it, so the
    /// client never has to change the networked eye on its own.
    /// </summary>
    [Test]
    public async Task WheelchairViewFollowsTheRider()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid mob = default, chair = default;

        await server.WaitPost(() =>
        {
            mob = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            chair = server.EntMan.SpawnAttachedTo("VehicleWheelchair", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var buckle = server.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(mob, mob, chair, popup: false), Is.True);
            Assert.That(server.EntMan.GetComponent<EyeComponent>(mob).Target, Is.EqualTo(chair));
        });

        // Past the buckle's unbuckle delay.
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedBuckleSystem>().TryUnbuckle(mob, mob, popup: false), Is.True);
            Assert.That(server.EntMan.GetComponent<EyeComponent>(mob).Target, Is.Null);

            server.EntMan.DeleteEntity(mob);
            server.EntMan.DeleteEntity(chair);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// #1272: trade crates bought one after another spawn inside their vendor and jam into the walls round it. The space
    /// cleanup's wall-stuck sweep used to delete those at their 100-thaler static price; now it keeps them.
    /// </summary>
    [Test]
    public async Task VendedCratesJammedInWallsAreKept()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var crates = new List<EntityUid>();
        EntityUid vendor = default;

        // MMC Hokkaido's trade vendor stands in a nook: walled in on three sides.
        await server.WaitPost(() =>
        {
            // Putting jammed crates to sleep part way changes how many end up in a wall from run to run.
            server.CfgMan.SetCVar(WGJamSleepCVars.Seconds, 0f);
            var maps = server.System<SharedMapSystem>();
            var plating = server.Resolve<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = -4; x < 5; x++)
            for (var y = -4; y < 5; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(plating));
            vendor = server.EntMan.SpawnAttachedTo("WGVendingMachineTraderHokkaido", new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
            server.EntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid.Owner, new Vector2(-0.5f, 0.5f)));
            server.EntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 1.5f)));
            server.EntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, -0.5f)));
        });

        // A crate where the vendor ejects one, every half second.
        for (var i = 0; i < 8; i++)
        {
            await server.WaitPost(() => crates.Add(server.EntMan.SpawnAttachedTo("TradeGoodLuxuries",
                server.EntMan.GetComponent<TransformComponent>(vendor).Coordinates)));
            await pair.RunTicksSync(30);
        }
        await pair.RunTicksSync(300);

        await server.WaitAssertion(() =>
        {
            var cleanup = server.System<SpaceCleanupSystem>();
            var maps = server.System<SharedMapSystem>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var should = typeof(SpaceCleanupSystem).GetMethod("ShouldEntityCleanup", flags, new[] { typeof(EntityUid) })!;
            var jammed = 0;
            foreach (var crate in crates)
            {
                var xform = server.EntMan.GetComponent<TransformComponent>(crate);
                // Jammed: the crate's centre sits on a wall tile, however far in (#1699 made shallow ones not stuck).
                var tile = maps.TileIndicesFor(map.Grid.Owner, map.Grid.Comp, xform.Coordinates);
                foreach (var anchored in maps.GetAnchoredEntities(map.Grid.Owner, map.Grid.Comp, tile))
                {
                    if (server.EntMan.GetComponent<MetaDataComponent>(anchored).EntityPrototype?.ID == "WallSolid")
                        jammed++;
                }
                Assert.That((bool) should.Invoke(cleanup, new object[] { crate })!, Is.False, $"crate at {xform.LocalPosition} would be deleted");
            }

            Assert.That(jammed, Is.GreaterThan(0), "no crate jammed into a wall, so the test proves nothing");

            // Physics never leaves a jammed crate at a set depth, so the paid-for rule a deep one is judged on is checked
            // directly, against an otherwise identical crate that wasn't traded.
            var unpaid = server.EntMan.SpawnAttachedTo("TradeGoodLuxuries", new EntityCoordinates(map.Grid.Owner, new Vector2(3.5f, 3.5f)));
            server.EntMan.RemoveComponent<WGTradeOriginComponent>(unpaid);
            Assert.That(cleanup.WGCleansIfStuck(crates[0]), Is.False, "a trade crate deep in a wall would be deleted.");
            Assert.That(cleanup.WGCleansIfStuck(unpaid), Is.True,
                "an untraded crate deep in a wall is kept too, so the paid-for check proves nothing.");
            server.CfgMan.SetCVar(WGJamSleepCVars.Seconds, WGJamSleepCVars.Seconds.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// #1272, deep controls: a traded and an untraded crate held at the centres of two walls, with position correction off
    /// so the walls can't push them out, go through the whole cleanup decision, on the fast path and the upstream
    /// fallback. The traded one is kept and the untraded one is selected.
    /// </summary>
    [Test]
    public async Task DeepTradedCrateIsKeptAndUntradedIsSelected()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var cfg = server.Resolve<IConfigurationManager>();
        var positionIterations = cfg.GetCVar(CVars.PositionIterations);
        var maxValue = cfg.GetCVar(MonoCVars.SpaceCleanupMaxValue);
        EntityUid paid = default, unpaid = default;

        try
        {
            await server.WaitPost(() =>
            {
                cfg.SetCVar(CVars.PositionIterations, 0);
                var em = server.EntMan;
                var maps = server.System<SharedMapSystem>();
                var plating = server.Resolve<ITileDefinitionManager>()["Plating"].TileId;
                // One unbroken strip from the test map's own tile: a gap would split the grid on the next tick, and the
                // split-off pieces were swept away with the crates on them.
                for (var x = 0; x <= 4; x++)
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), new Tile(plating));
                foreach (var x in new[] { 2, 4 })
                    em.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid.Owner, new Vector2(x + 0.5f, 0.5f)));

                paid = em.SpawnAttachedTo("TradeGoodLuxuries", new EntityCoordinates(map.Grid.Owner, new Vector2(2.5f, 0.5f)));
                unpaid = em.SpawnAttachedTo("TradeGoodLuxuries", new EntityCoordinates(map.Grid.Owner, new Vector2(4.5f, 0.5f)));
                em.RemoveComponent<WGTradeOriginComponent>(unpaid);
                foreach (var crate in new[] { paid, unpaid })
                {
                    server.System<CollisionWakeSystem>().SetEnabled(crate, false);
                    server.System<SharedPhysicsSystem>().WakeBody(crate);
                }
            });

            // Enough for the contacts to form; with no position iterations nothing moves the crates.
            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                var em = server.EntMan;
                var cleanup = server.System<SpaceCleanupSystem>();
                var stuck = typeof(SpaceCleanupSystem).GetMethod("GetWallStuck", BindingFlags.Instance | BindingFlags.NonPublic)!;
                bool Stuck(EntityUid crate) =>
                    (bool) stuck.Invoke(cleanup, new object[] { new Entity<TransformComponent>(crate, em.GetComponent<TransformComponent>(crate)) })!;

                Assert.That(Stuck(paid) && Stuck(unpaid), Is.True,
                    $"the crates aren't held deep in their walls ({em.GetComponent<TransformComponent>(paid).LocalPosition}, {em.GetComponent<TransformComponent>(unpaid).LocalPosition}), so the test proves nothing.");

                Assert.Multiple(() =>
                {
                    Assert.That(cleanup.WGShouldEntityCleanup(paid, 1f), Is.False, "fast path: a traded crate deep in a wall is deleted.");
                    Assert.That(cleanup.WGShouldEntityCleanup(unpaid, 1f), Is.True, "fast path: an untraded crate deep in a wall is kept.");
                });

                // An unbounded price cap makes the fast path step aside for the upstream check.
                cfg.SetCVar(MonoCVars.SpaceCleanupMaxValue, float.PositiveInfinity);
                Assert.Multiple(() =>
                {
                    Assert.That(cleanup.WGShouldEntityCleanup(paid, 1f), Is.False, "fallback: a traded crate deep in a wall is deleted.");
                    Assert.That(cleanup.WGShouldEntityCleanup(unpaid, 1f), Is.True, "fallback: an untraded crate deep in a wall is kept.");
                });
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                cfg.SetCVar(CVars.PositionIterations, positionIterations);
                cfg.SetCVar(MonoCVars.SpaceCleanupMaxValue, maxValue);
            });
        }

        await pair.CleanReturnAsync();
    }
}
