#nullable enable
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._Mono.FireControl;
using Content.Server._WG.Shipyard;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._Mono.Economy.Components;
using Content.Shared.Containers.ItemSlots;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>
/// A resold ship gets back what its machines only set up at map init, which a loaded grid never runs.
/// </summary>
[TestFixture]
[TestOf(typeof(UsedShipReinitSystem))]
public sealed class UsedShipReinitTest
{
    [Test]
    public async Task CashSlotComesBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var itemSlots = entMan.System<ItemSlotsSystem>();
        var reinit = entMan.System<UsedShipReinitSystem>();

        await server.WaitAssertion(() =>
        {
            var vendor = entMan.SpawnEntity("VendingMachineCola", map.GridCoords);
            var slotName = entMan.GetComponent<CreditReceiverComponent>(vendor).CashSlotName;

            // The slot list is not saved with the grid, so a resold machine loads without it.
            Assert.That(itemSlots.TryGetSlot(vendor, slotName, out var slot), Is.True);
            itemSlots.RemoveItemSlot(vendor, slot!);
            Assert.That(itemSlots.TryGetSlot(vendor, slotName, out _), Is.False);

            reinit.ReinitLoadedShip(map.Grid.Owner);

            Assert.That(itemSlots.TryGetSlot(vendor, slotName, out _), Is.True,
                "A resold ship's vending machine came back without its cash slot.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// #1996: a gun's hardpoint link is set on map init and not saved, so a resold ship's guns never joined gunnery.
    /// </summary>
    [Test]
    public async Task GunsRejoinGunnery()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var grid = map.Grid.Owner;
        EntityUid gun = default, hardpoint = default, serverUid = default;

        await server.WaitAssertion(() =>
        {
            DrydockTest.SetFloor(pair, grid, 5);
            serverUid = entMan.SpawnEntity(null, map.GridCoords);
            var fireServer = entMan.AddComponent<FireControlServerComponent>(serverUid);
            fireServer.ConnectedGrid = grid;
            fireServer.ProcessingPower = 100;
            entMan.EnsureComponent<FireControlGridComponent>(grid).ControllingServer = serverUid;

            hardpoint = DrydockTest.SpawnAnchored(pair, grid, "HardpointEnergyHeavy", new Vector2i(2, 2));
            gun = DrydockTest.SpawnAnchored(pair, grid, "WeaponTurretSunder", new Vector2i(2, 2));

            // As the grid loads from its saved copy: neither side of the link is written out.
            entMan.GetComponent<HardpointAnchorableOnlyComponent>(gun).anchoredTo = null;
            entMan.GetComponent<HardpointComponent>(hardpoint).anchoring = null;
            entMan.GetComponent<FireControllableComponent>(gun).ControllingServer = null;

            entMan.System<UsedShipReinitSystem>().ReinitLoadedShip(grid);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<HardpointAnchorableOnlyComponent>(gun).anchoredTo, Is.EqualTo(hardpoint),
                    "A resold ship's gun was not mounted on its hardpoint again.");
                Assert.That(entMan.GetComponent<FireControllableComponent>(gun).ControllingServer, Is.EqualTo(serverUid),
                    "A resold ship's gun did not rejoin gunnery.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
