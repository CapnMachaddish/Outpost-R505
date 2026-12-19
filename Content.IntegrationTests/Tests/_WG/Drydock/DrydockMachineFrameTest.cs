#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.ShipRepair;
using Content.Server._WG.Drydock;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Drydock;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>A drydock rebuilds a machine that was left as a frame on its spot (report 1935).</summary>
[TestFixture]
[TestOf(typeof(WGDrydockSystem))]
public sealed class DrydockMachineFrameTest
{
    private static readonly Vector2i ThrusterTile = new(1, 1);

    /// <summary>A thruster broken down to a machine frame is listed for rebuild; the rebuild replaces the frame.</summary>
    [Test]
    [TestCase("MachineFrame")]
    [TestCase("MachineFrameDestroyed")]
    [TestCase("UnfinishedMachineFrame2x1")]
    public async Task FrameOnSpotIsRebuilt(string frameProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var drydock = server.System<WGDrydockSystem>();
        var console = new WGDrydockConsoleComponent { Berth = "T" };
        EntityUid frame = default;

        await server.WaitAssertion(() =>
        {
            DrydockTest.SetFloor(pair, grid, 5);
            var thruster = Spawn(pair, grid, "Thruster", ThrusterTile);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);

            em.DeleteEntity(thruster);
            frame = Spawn(pair, grid, frameProto, ThrusterTile);

            var items = drydock.BuildRepairItems(grid, console).Where(i => i.Kind == WGDrydockWorkKind.Entity).ToList();
            Assert.That(items, Has.Count.EqualTo(1), "The thruster under the frame should be listed for rebuild.");
            drydock.ApplyItem(grid, items[0]);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(frame), Is.True, "The frame should give way to the rebuilt thruster.");
            var thrusters = 0;
            var query = em.AllEntityQueryEnumerator<ThrusterComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                if (xform.ParentUid == grid)
                    thrusters++;
            }

            Assert.That(thrusters, Is.EqualTo(1), "The thruster should be rebuilt.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A frame a player built where a snapshot pipe stood is left alone: only a machine's rebuild clears frames.</summary>
    [Test]
    public async Task FrameOnPipeSpotIsKept()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var drydock = server.System<WGDrydockSystem>();
        var console = new WGDrydockConsoleComponent { Berth = "T" };
        EntityUid frame = default;

        await server.WaitAssertion(() =>
        {
            DrydockTest.SetFloor(pair, grid, 5);
            var pipe = Spawn(pair, grid, "GasPipeStraight", ThrusterTile);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);

            em.DeleteEntity(pipe);
            frame = Spawn(pair, grid, "MachineFrame", ThrusterTile);

            foreach (var item in drydock.BuildRepairItems(grid, console).Where(i => i.Kind == WGDrydockWorkKind.Entity))
            {
                drydock.ApplyItem(grid, item);
            }
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
            Assert.That(em.Deleted(frame), Is.False, "Rebuilding a pipe must not delete a frame a player built."));

        await pair.CleanReturnAsync();
    }

    private static EntityUid Spawn(TestPair pair, EntityUid grid, string proto, Vector2i tile)
    {
        var em = pair.Server.EntMan;
        var uid = em.SpawnAttachedTo(proto, new EntityCoordinates(grid, new Vector2(tile.X + 0.5f, tile.Y + 0.5f)));
        var xform = em.GetComponent<TransformComponent>(uid);
        if (!xform.Anchored)
            pair.Server.System<SharedTransformSystem>().AnchorEntity(uid, xform);
        return uid;
    }
}
