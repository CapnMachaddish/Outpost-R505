#nullable enable
using System.Linq;
using Content.Client.Popups;
using Content.Server._WG.MachineMagnet;
using Content.Server.Power.Components;
using Content.Server.Storage.Components;
using Content.Shared._Goobstation.Factory;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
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

    /// <summary>Every machine's magnet says what it took, the material silo's and the ones that store whole items alike.</summary>
    [TestCase("MachineMaterialSilo", "SheetSteel")]
    [TestCase("WGMachinePartsSilo", "ElectromagnetEconomy1")]
    [TestCase("AmmoLoader", "CharonSlugAmmo")]
    public async Task SaysWhatItTook(string machineProto, string stock)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var client = pair.Client;
        var entities = server.EntMan;
        EntityUid machine = default, watcher = default;
        var text = string.Empty;

        await server.WaitPost(() =>
        {
            machine = entities.SpawnAttachedTo(machineProto, map.GridCoords);
            watcher = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, watcher);
            SetPowered(server, machine, true);
        });
        await pair.RunTicksSync(10);

        await server.WaitPost(() =>
        {
            var item = entities.SpawnAttachedTo(stock, map.GridCoords);
            text = Loc.GetString("machine-insert-item", ("user", machine), ("machine", machine), ("item", item));
            server.System<WGMachineMagnetSystem>().SetEnabled(machine, true);
            if (entities.TryGetComponent(machine, out MaterialStorageMagnetPickupComponent? magnet))
                magnet.MagnetEnabled = true;
        });

        var seen = false;
        for (var i = 0; i < ScanTicks && !seen; i += 5)
        {
            await pair.RunTicksSync(5);
            await client.WaitPost(() => seen = client.System<PopupSystem>().WorldLabels.Any(label => label.Text.Contains(text)));
        }

        Assert.That(seen, $"No popup said: {text}");
        await server.WaitPost(() => entities.DeleteEntity(watcher));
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
