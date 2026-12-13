#nullable enable
using System.Numerics;
using Content.Server._WG.Performance;
using Content.Server._WG.ShipCombat;
using Content.Shared._WG.CCVar;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>The cuts from the 150-player profile of 8-9 Dec keep each system's behaviour.</summary>
[TestFixture]
public sealed class WGHeavyLoadTest
{
    /// <summary>Only guns with an aim point are turned each tick, and a gun drops out once it stops following one.</summary>
    [Test]
    [TestOf(typeof(WGTurretTraverseSystem))]
    public async Task TurretsLeaveTheWalkWhenIdle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var traverse = server.System<WGTurretTraverseSystem>();
        var map = await pair.CreateTestMap();
        // A tick drops anything an earlier test on this server left behind.
        await server.WaitRunTicks(1);

        EntityUid gun = default;
        EntityUid idle = default;
        await server.WaitAssertion(() =>
        {
            gun = entMan.SpawnEntity(null, map.MapCoords);
            entMan.AddComponent<WGTurretTraverseComponent>(gun);
            idle = entMan.SpawnEntity(null, map.MapCoords);
            entMan.AddComponent<WGTurretTraverseComponent>(idle);

            Assert.That(traverse.AimingCount, Is.Zero, "A gun nobody aimed should not be walked.");
            traverse.TryLay(gun, new EntityCoordinates(map.MapUid, new Vector2(10f, 0f)), new Vector2(1f, 0f));
            Assert.That(traverse.AimingCount, Is.EqualTo(1), "An aimed gun should be walked.");
        });

        // The aim point is held for 3 s after the last order.
        await server.WaitRunTicks(150);
        await server.WaitAssertion(() =>
        {
            Assert.That(traverse.AimingCount, Is.Zero, "A gun whose aim lapsed should leave the walk.");
            Assert.That(entMan.GetComponent<WGTurretTraverseComponent>(gun).AimTarget, Is.Null, "Its aim point should be dropped.");

            traverse.TryLay(gun, new EntityCoordinates(map.MapUid, new Vector2(10f, 0f)), new Vector2(1f, 0f));
            entMan.DeleteEntity(gun);
            entMan.DeleteEntity(idle);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(traverse.AimingCount, Is.Zero, "A deleted gun should leave the walk.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// <see cref="WGGridDeleteSystem.TryQueueDel"/> takes a grid with children off its map when there is a budget, and
    /// leaves it to the caller when there isn't, so callers that must delete at once still can.
    /// </summary>
    [Test]
    [TestOf(typeof(WGGridDeleteSystem))]
    public async Task TryQueueDelLeavesTheGridToTheCallerWithoutABudget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var deleter = server.System<WGGridDeleteSystem>();
        var map = await pair.CreateTestMap();

        EntityUid spread = default;
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, 0f);
            var kept = MakeGrid(entMan, maps, map.MapId);
            Assert.That(deleter.TryQueueDel(kept), Is.False, "With no budget the caller deletes the grid.");
            Assert.That(entMan.GetComponent<TransformComponent>(kept).MapUid, Is.EqualTo(map.MapUid), "It should be left where it was.");
            Assert.That(entMan.IsQueuedForDeletion(kept), Is.False, "It should not be queued behind the caller's back.");
            entMan.DeleteEntity(kept);

            server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, 2f);
            spread = MakeGrid(entMan, maps, map.MapId);
            Assert.That(deleter.TryQueueDel(spread), Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(spread).MapUid, Is.Not.EqualTo(map.MapUid), "A queued grid leaves its map at once.");
            Assert.That(deleter.TryQueueDel(spread), Is.True, "A grid already queued counts as queued.");
            Assert.That(deleter.Pending, Is.EqualTo(1));
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(spread), Is.False, "The queued grid should be gone.");
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid MakeGrid(IEntityManager entMan, SharedMapSystem maps, MapId mapId)
    {
        var grid = maps.CreateGridEntity(mapId);
        maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(1));
        entMan.SpawnEntity(null, new EntityCoordinates(grid.Owner, new Vector2(0.5f, 0.5f)));
        return grid.Owner;
    }
}
