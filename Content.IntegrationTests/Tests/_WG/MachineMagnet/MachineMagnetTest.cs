#nullable enable
using Content.Server._WG.MachineMagnet;
using Content.Server.Power.Components;
using Content.Shared._Goobstation.Factory;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.MachineMagnet;

/// <summary>
/// A machine magnet pulls in what its machine stores, only while switched on and powered, and never out of a container. The
/// parts silo also takes parts from a robotic arm.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMachineMagnetSystem))]
public sealed class MachineMagnetTest
{
    /// <summary>Ticks for at least one scan of a magnet, which runs once a second.</summary>
    private const int ScanTicks = 90;

    [TestCase("WGMachinePartsSilo", "fabrication_parts", "ElectromagnetEconomy1", "Wirecutter")]
    [TestCase("AmmoLoader", "ammo_loader", "CharonSlugAmmo", "WeaponShotgunDoubleBarreled")]
    public async Task PullsLooseStock(string machineProto, string containerId, string stock, string other)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entities = server.EntMan;
        var containers = server.System<SharedContainerSystem>();
        var magnets = server.System<WGMachineMagnetSystem>();

        EntityUid machine = default, loose = default, boxed = default, refused = default;
        BaseContainer store = default!, box = default!;
        await server.WaitAssertion(() =>
        {
            machine = entities.SpawnAttachedTo(machineProto, map.GridCoords);
            store = containers.GetContainer(machine, containerId);
            loose = entities.SpawnAttachedTo(stock, map.GridCoords);
            refused = entities.SpawnAttachedTo(other, map.GridCoords);
            boxed = entities.SpawnAttachedTo(stock, map.GridCoords);
            box = containers.EnsureContainer<Container>(entities.SpawnAttachedTo(null, map.GridCoords), "wg_test");
            Assert.That(containers.Insert(boxed, box));
            Assert.That(entities.GetComponent<TransformComponent>(machine).Anchored);
        });

        // Powered but switched off, as it starts.
        await server.WaitPost(() => SetPowered(server, machine, true));
        await server.WaitRunTicks(ScanTicks);
        await server.WaitAssertion(() => Assert.That(store.ContainedEntities, Is.Empty, "The magnet starts on."));

        await server.WaitPost(() =>
        {
            SetPowered(server, machine, false);
            magnets.SetEnabled(machine, true);
        });
        await server.WaitRunTicks(ScanTicks);
        await server.WaitAssertion(() => Assert.That(store.ContainedEntities, Is.Empty, "The magnet works without power."));

        await server.WaitPost(() => SetPowered(server, machine, true));
        await server.WaitRunTicks(ScanTicks);
        await server.WaitAssertion(() =>
        {
            Assert.That(store.ContainedEntities, Is.EquivalentTo(new[] { loose }));
            Assert.That(box.Contains(boxed), "The magnet took an item out of a container.");
            Assert.That(entities.EntityExists(refused));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PartsSiloTakesPartsFromAnArm()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entities = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var silo = entities.SpawnAttachedTo("WGMachinePartsSilo", map.GridCoords);
            var part = entities.SpawnAttachedTo("ElectromagnetEconomy1", map.GridCoords);
            // A recipe part too, but a tool, which the silo refuses by hand.
            var other = entities.SpawnAttachedTo("Wirecutter", map.GridCoords);
            entities.EnsureComponent<AutomatedComponent>(silo);

            var slot = server.System<AutomationSystem>().GetSlot(silo, "WGAutomationSlotParts", true);
            Assert.That(slot, Is.Not.Null, "An upgraded parts silo has no input for parts.");

            SetPowered(server, silo, false);
            Assert.That(slot!.CanInsert(part), Is.False, "The silo takes parts without power.");

            SetPowered(server, silo, true);
            Assert.That(slot.Insert(other), Is.False, "The silo took a tool.");
            Assert.That(slot.Insert(part));
            Assert.That(server.System<SharedContainerSystem>().GetContainer(silo, "fabrication_parts").Contains(part));
        });
        await pair.CleanReturnAsync();
    }

    private static void SetPowered(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid uid, bool powered)
    {
        server.System<SharedPowerReceiverSystem>().SetNeedsPower(uid, !powered);
        server.EntMan.GetComponent<ApcPowerReceiverComponent>(uid).Powered = powered;
    }
}
