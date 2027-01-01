#nullable enable
using System.Numerics;
using Content.Server._Crescent.Dispenser;
using Content.Server._Mono.VendingMachine;
using Content.Server._WG.TradeGoods.Components;
using Content.Shared._Crescent.Dispenser;
using Content.Shared.DragDrop;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.TradeGoods;

/// <summary>
/// A cargo chute refuses trade goods bought on its own grid and still pays for goods bought on another station and
/// hauled in.
/// </summary>
[TestFixture]
[TestOf(typeof(DispenserSystem))]
public sealed class TradeChuteTest
{
    // Caelestinus Central maps this vendor next to this chute, which lists goods the vendor sells.
    private const string ChuteProto = "CargoChuteTradeMall";
    private const string VendorProto = "VendingMachineTraderDepot";
    private const string CrateProto = "TradeGoodFabric";

    /// <summary>A borg can drag scrap onto Anvilhold's chute, with the same origin check as a hand delivery.</summary>
    [Test]
    public async Task BorgDragsScrapOntoChute()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var minds = server.System<SharedMindSystem>();
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        EntityUid borg = default, chute = default, local = default, scrap = default;

        await server.WaitPost(() =>
        {
            chute = TradeTestWorld.MarketChute(entities, map, "WGCargoChuteAnvilhold");
            borg = entities.SpawnAttachedTo("BorgChassisEngineer", map.GridCoords);
            var containers = server.System<SharedContainerSystem>();
            var cell = entities.SpawnAttachedTo("PowerCellHigh", map.GridCoords);
            containers.Insert(cell, containers.GetContainer(borg, "cell_slot"), force: true);
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, borg);

            var vendor = entities.SpawnAttachedTo(VendorProto, map.GridCoords);
            local = entities.SpawnAttachedTo("TradeGoodScrap", map.GridCoords);
            server.System<VendingMachinePurchaseSystem>().MarkAsPurchased(local, vendor, 1000);
            scrap = entities.SpawnAttachedTo("TradeGoodScrap", map.GridCoords);
        });
        await pair.RunTicksSync(10);

        void Drop(EntityUid crate)
        {
            var em = client.EntMan;
            var dragged = pair.ToClientUid(crate);
            var target = pair.ToClientUid(chute);
            var drag = new CanDragEvent();
            em.EventBus.RaiseLocalEvent(dragged, ref drag);
            Assert.That(drag.Handled, Is.True);
            var check = new CanDropTargetEvent(pair.ToClientUid(borg), dragged);
            em.EventBus.RaiseLocalEvent(target, ref check);
            Assert.That(check.CanDrop, Is.True);
            em.RaisePredictiveEvent(new DragDropRequestEvent(em.GetNetEntity(dragged), em.GetNetEntity(target)));
        }

        await client.WaitAssertion(() => Drop(local));
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(local), Is.False);
            Assert.That(TradeTestHelpers.CashOnMap(entities, map.MapId), Is.Zero);
        });

        await client.WaitAssertion(() => Drop(scrap));
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(scrap), Is.True);
            Assert.That(TradeTestHelpers.CashOnMap(entities, map.MapId), Is.GreaterThan(0));
            minds.WipeMind(session.ContentData()?.Mind);
        });
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChuteRefusesLocalGoods()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var mapMan = server.System<SharedMapSystem>();
        var mapSys = entMan.System<SharedMapSystem>();
        var xformSys = entMan.System<SharedTransformSystem>();
        var interaction = entMan.System<SharedInteractionSystem>();
        var purchase = entMan.System<VendingMachinePurchaseSystem>();

        var chute = EntityUid.Invalid;
        var user = EntityUid.Invalid;
        var local = EntityUid.Invalid;
        var imported = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            entMan.AddComponent<WGTradeMarketMapComponent>(map.MapUid);
            var coords = map.GridCoords;
            chute = entMan.SpawnAttachedTo(ChuteProto, coords);
            user = entMan.SpawnAttachedTo(null, coords);

            var chuteComp = entMan.GetComponent<DispenserComponent>(chute);
            Assert.That(chuteComp.Inventory.ContainsKey(CrateProto), Is.True,
                $"{ChuteProto} no longer takes {CrateProto}; pick a crate it does take.");

            var vendor = entMan.SpawnAttachedTo(VendorProto, coords);
            local = entMan.SpawnAttachedTo(CrateProto, coords);
            purchase.MarkAsPurchased(local, vendor, 1000);

            // Another station well past the haul distance: its crate is stamped there, then carried to the chute.
            var otherGrid = mapMan.CreateGridEntity(map.MapId);
            mapSys.SetTile(otherGrid.Owner, otherGrid.Comp, Vector2i.Zero, map.Tile.Tile);
            xformSys.SetLocalPosition(otherGrid.Owner, new Vector2(4000f, 0f));

            var otherVendor = entMan.SpawnAttachedTo(VendorProto, new EntityCoordinates(otherGrid.Owner, 0.5f, 0.5f));
            imported = entMan.SpawnAttachedTo(CrateProto, new EntityCoordinates(otherGrid.Owner, 0.5f, 0.5f));
            purchase.MarkAsPurchased(imported, otherVendor, 1000);
            xformSys.SetCoordinates(imported, coords);
            Assert.That(purchase.WasPurchasedOnGrid(imported, otherGrid.Owner), Is.True,
                "The imported crate wasn't stamped with the other grid, so it can't test goods bought elsewhere.");

            Assert.That(interaction.InteractUsing(user, local, chute, coords, false, false), Is.True,
                "The chute should handle a crate it trades, even when refusing it.");
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(local), Is.False, "The chute took a crate bought on its own grid.");
            Assert.That(TradeTestHelpers.CashOnMap(entMan, map.MapId), Is.Zero, "The chute paid for a crate bought on its own grid.");

            Assert.That(interaction.InteractUsing(user, imported, chute, map.GridCoords, false, false), Is.True);
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(imported), Is.True, "The chute refused a crate bought on another station.");
            Assert.That(TradeTestHelpers.CashOnMap(entMan, map.MapId), Is.GreaterThan(0), "The chute didn't pay for a crate bought on another station.");
        });

        await pair.CleanReturnAsync();
    }
}

/// <summary>Shared bits for the trade-goods tests.</summary>
public static class TradeTestHelpers
{
    /// <summary>Thalers lying loose on a map, as cash stacks.</summary>
    public static int CashOnMap(IEntityManager entMan, MapId map)
    {
        return StackOnMap(entMan, map, "SpaceCash");
    }

    /// <summary>The total count of loose stacks on a map whose prototype ID starts with a prefix.</summary>
    public static int StackOnMap(IEntityManager entMan, MapId map, string prefix)
    {
        var total = 0;
        var query = entMan.AllEntityQueryEnumerator<StackComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out _, out var stack, out var xform, out var meta))
        {
            if (xform.MapID == map && meta.EntityPrototype?.ID.StartsWith(prefix) == true)
                total += stack.Count;
        }

        return total;
    }
}
