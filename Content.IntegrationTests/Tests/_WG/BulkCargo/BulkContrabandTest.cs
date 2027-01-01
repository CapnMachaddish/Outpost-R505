#nullable enable
using System.Linq;
using Content.Server._NF.Bank;
using Content.Server._WG.BulkCargo;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.Power.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.BulkCargo;

/// <summary>
/// Report 2586: the fence vendor's bulk screen sells smuggling crates at their fixed price, a few an order, and delivers
/// them to a zone.
/// </summary>
[TestFixture]
[TestOf(typeof(WGCargoBulkOrderSystem))]
public sealed class BulkContrabandTest
{
    private const string Contraband = "WGTradeGoodContraband";

    [Test]
    public async Task SmugglingCratesSellInSmallOrders()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var market = em.System<WGTradeMarketSystem>();
        var zones = em.System<WGCargoDeliveryZoneSystem>();
        var orders = em.System<WGCargoBulkOrderSystem>();
        var bank = em.System<BankSystem>();

        await server.WaitAssertion(() =>
        {
            var buyer = BulkCargoTestWorld.Payer(pair, map.MapId);
            var grid = map.Grid.Owner;
            BulkCargoTestWorld.Floor(em, grid, map.Tile.Tile, 12, 12);
            var vendor = em.SpawnAttachedTo("WGVendingMachineFence", new EntityCoordinates(grid, 9.5f, 9.5f));
            var power = em.EnsureComponent<ApcPowerReceiverComponent>(vendor);
            power.NeedsPower = false;
            power.PowerDisabled = false;
            power.Powered = true;
            Assert.That(zones.TryPair(BulkCargoTestWorld.Marker(em, grid, 0, 0), BulkCargoTestWorld.Marker(em, grid, 3, 3), out var zone), Is.True);

            var limit = market.Profile(grid).ContrabandOrderLimit;
            var price = market.BuyQuote(vendor, Contraband)!.Value.Amount;
            var product = orders.BuildState(vendor).Products.Single(entry => entry.Id == Contraband);
            Assert.That(product.Crate, Is.True, "The screen still vends smuggling crates one at a time.");
            Assert.That(product.OrderLimit, Is.EqualTo(limit).And.GreaterThan(1));
            Assert.That(product.UnitPrice, Is.EqualTo(price));

            Assert.That(market.CartQuote(vendor, new[] { new WGTradeBulkLine(Contraband, limit + 1) }), Is.Null, "An order went past the limit.");
            Assert.That(market.CartQuote(vendor, new[] { new WGTradeBulkLine(Contraband, limit), new WGTradeBulkLine(Contraband, 1) }), Is.Null,
                "Two lines went past the limit.");

            var cart = new[] { new WGTradeBulkLine(Contraband, limit) };
            var priced = market.CartQuote(vendor, cart)!;
            Assert.That(priced.Total, Is.EqualTo(price * limit), "Every crate should cost the fixed price.");

            bank.TryGetBalance(buyer, out var before);
            var order = orders.PlaceOrder(vendor, buyer, orders.Quote(vendor, buyer, cart, zone)!.Value, priced.Total, out var error);
            Assert.That(order, Is.Not.Null, error ?? string.Empty);
            Assert.That(orders.DeliverNext(order!.Value), Is.True);
            var crates = em.EntityQueryEnumerator<WGBulkPurchasedComponent, MetaDataComponent>();
            Assert.That(crates.MoveNext(out _, out var crate), Is.True);
            Assert.That(crate!.EntityPrototype?.ID, Is.EqualTo(Contraband));

            // What hasn't arrived is refunded at what it cost, and the price has not moved.
            Assert.That(orders.TryCancel(buyer, order.Value), Is.True);
            bank.TryGetBalance(buyer, out var after);
            Assert.That(before - after, Is.EqualTo(price));
            Assert.That(market.BuyQuote(vendor, Contraband)!.Value.Amount, Is.EqualTo(price));
        });

        await pair.CleanReturnAsync();
    }
}
