#nullable enable
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._Mono.FireControl;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Shipyard;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._Mono.Economy.Components;
using Content.Shared.Atmos;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Weapons.Ranged.Components;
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
            var vendor = entMan.SpawnAttachedTo("VendingMachineCola", map.GridCoords);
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

    /// <summary>Report 2583: a resold ship's pipes came back empty, so its reactor could not start.</summary>
    [Test]
    public async Task PipesKeepTheirGas()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var nodes = entMan.System<NodeContainerSystem>();
        EntityUid grid = default, pipe = default;
        EntityUid? loaded = null;

        await server.WaitPost(() =>
        {
            grid = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId).Owner;
            DrydockTest.SetFloor(pair, grid, 3);
            pipe = DrydockTest.SpawnAnchored(pair, grid, "GasPipeStraight", new Vector2i(1, 0));
            DrydockTest.SpawnAnchored(pair, grid, "GasPipeStraight", new Vector2i(1, 1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(nodes.TryGetNode(pipe, "pipe", out PipeNode? node), Is.True);
            node!.Air.AdjustMoles(Gas.Nitrogen, 500f);
            node.Air.Temperature = 400f;

            entMan.System<UsedShipReinitSystem>().StorePipeGas(grid);
            var shipyard = entMan.System<ShipyardSystem>();
            Assert.That(shipyard.TrySaveShip(grid, out var data), Is.True, "The ship should copy.");
            entMan.DeleteEntity(grid);
            Assert.That(shipyard.TryAddSavedShip(data!, out loaded), Is.True, "The copy should load.");
            entMan.System<UsedShipReinitSystem>().ReinitLoadedShip(loaded!.Value);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var pipes = 0;
            var aboard = entMan.GetComponent<TransformComponent>(loaded!.Value).ChildEnumerator;
            while (aboard.MoveNext(out var child))
            {
                if (!nodes.TryGetNode(child, "pipe", out PipeNode? node))
                    continue;

                pipes++;
                Assert.That(node!.Air.GetMoles(Gas.Nitrogen), Is.EqualTo(500f).Within(1f), "The pipes should hold what they were sold with.");
                Assert.That(node.Air.Temperature, Is.EqualTo(400f).Within(1f));
            }

            Assert.That(pipes, Is.EqualTo(2), "Precondition: both pipes came with the copy.");
            entMan.DeleteEntity(loaded.Value);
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
            serverUid = entMan.SpawnAttachedTo(null, map.GridCoords);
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

    /// <summary>
    /// #2108: a gun's fire rate is worked out on map init and not saved, so a resold ship's guns never shot.
    /// </summary>
    [Test]
    public async Task GunsKeepTheirFireRate()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var shipyard = entMan.System<ShipyardSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId).Owner;
            DrydockTest.SetFloor(pair, grid, 3);
            DrydockTest.SpawnAnchored(pair, grid, "HardpointEnergyHeavy", new Vector2i(1, 1));
            DrydockTest.SpawnAnchored(pair, grid, "WeaponTurretSunder", new Vector2i(1, 1));

            Assert.That(shipyard.TrySaveShip(grid, out var data), Is.True, "The ship should copy.");
            Assert.That(shipyard.TryAddSavedShip(data!, out var loaded), Is.True, "The copy should load.");

            GunComponent? gun = null;
            var aboard = entMan.GetComponent<TransformComponent>(loaded!.Value).ChildEnumerator;
            while (aboard.MoveNext(out var child))
            {
                if (entMan.TryGetComponent<GunComponent>(child, out var found))
                    gun = found;
            }

            Assert.That(gun, Is.Not.Null, "The copy should carry its gun.");
            Assert.That(gun!.FireRateModified, Is.Zero, "Precondition: a loaded gun has no working fire rate.");

            entMan.System<UsedShipReinitSystem>().ReinitLoadedShip(loaded.Value);

            Assert.That(gun.FireRateModified, Is.EqualTo(gun.FireRate).Within(0.001f), "A resold ship's gun can't shoot.");
            entMan.DeleteEntity(loaded.Value);
            entMan.DeleteEntity(grid);
        });

        await pair.CleanReturnAsync();
    }
}
