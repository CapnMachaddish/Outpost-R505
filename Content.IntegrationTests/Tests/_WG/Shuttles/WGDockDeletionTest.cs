using System.Numerics;
using Content.Server._Mono.Detection;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>A port whose other half is gone is free again.</summary>
[TestFixture]
[TestOf(typeof(DockingSystem))]
public sealed class WGDockDeletionTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task APortIsFreeOnceTheOtherIsDeleted(bool wholeShip)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var docking = server.System<DockingSystem>();
        Entity<DockingComponent> host = default, ship = default, third = default;

        await server.WaitAssertion(() =>
        {
            entMan.DeleteEntity(map.Grid);
            host = Port(entMan, map.MapId, 0f);
            ship = Port(entMan, map.MapId, 10f);
            third = Port(entMan, map.MapId, 20f);
            docking.Dock(host, ship);
            Assert.That(host.Comp.DockedWith, Is.EqualTo(ship.Owner), "The two ports didn't dock.");

            entMan.DeleteEntity(wholeShip ? entMan.GetComponent<TransformComponent>(ship).GridUid!.Value : ship.Owner);
            Assert.That(host.Comp.DockedWith, Is.Null, "The port is still docked with one that is gone.");
            Assert.That(host.Comp.DockJointId, Is.Null, "The port still has the joint of the last docking.");
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            docking.Dock(host, third);
            Assert.That(third.Comp.DockedWith, Is.EqualTo(host.Owner), "The port can't be docked with again.");
            docking.Undock(host);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The ship that is left loses the flags the deleted one gave it, and no longer waits for it in a jump.</summary>
    [Test]
    public async Task AShipIsOnItsOwnOnceItsHostIsDeleted()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var docking = server.System<DockingSystem>();

        await server.WaitAssertion(() =>
        {
            entMan.DeleteEntity(map.Grid);
            var hostPort = Port(entMan, map.MapId, 0f);
            var shipPort = Port(entMan, map.MapId, 10f);
            var host = entMan.GetComponent<TransformComponent>(hostPort).GridUid!.Value;
            var ship = entMan.GetComponent<TransformComponent>(shipPort).GridUid!.Value;
            entMan.AddComponent<ApplyIFFFlagsToDockedShipsComponent>(host).Flags = IFFFlags.HideLabelAlways;
            docking.Dock(hostPort, shipPort);
            Assert.That(Flags(entMan, ship).HasFlag(IFFFlags.HideLabelAlways), "The host didn't hide the ship's label.");

            // Cooling down, a state in which a plain undocking leaves the link alone.
            var ftl = entMan.AddComponent<FTLComponent>(ship);
            ftl.State = FTLState.Cooldown;
            ftl.LinkedShuttle = host;

            entMan.DeleteEntity(host);
            Assert.That(Flags(entMan, ship).HasFlag(IFFFlags.HideLabelAlways), Is.False, "The ship kept the flags of a host that is gone.");
            Assert.That(ftl.LinkedShuttle, Is.Null, "The ship still waits for one that is gone.");
            entMan.RemoveComponent<FTLComponent>(ship);
        });
        await pair.CleanReturnAsync();
    }

    private static IFFFlags Flags(IEntityManager entMan, EntityUid grid)
    {
        return entMan.TryGetComponent<IFFComponent>(grid, out var iff) ? iff.Flags : IFFFlags.None;
    }

    /// <summary>A grid of one tile with a docking port on it.</summary>
    private static Entity<DockingComponent> Port(IEntityManager entMan, MapId map, float y)
    {
        var maps = entMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map);
        entMan.System<SharedTransformSystem>().SetLocalPosition(grid.Owner, new Vector2(0f, y));
        maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(1));
        var port = entMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
        return (port, entMan.GetComponent<DockingComponent>(port));
    }
}