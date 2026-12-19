using System.Collections.Generic;
using Content.Server._WG.CargoSales;
using Content.Server._WG.Construction;
using Content.Server._WG.FlatpackPrices;
using Content.Server._WG.ShipCommand;
using Content.Server.Cargo.Systems;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._WG.Drydock;
using Content.Shared.Construction.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Construction;

/// <summary>
/// A bought flatpack resells for 80% of what was paid, so reselling never profits; any other flatpack keeps its
/// normal price (#416).
/// </summary>
[TestFixture]
[TestOf(typeof(WGFlatpackResaleSystem))]
public sealed class WGFlatpackResaleTest
{
    private const string Flatpack = "WeaponTurretPinholeFlatpack";

    [Test]
    public async Task BoughtFlatpackResellsForEightyPercent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var pricing = server.System<PricingSystem>();
            var found = server.EntMan.SpawnAttachedTo(Flatpack, map.GridCoords);
            Assert.That(server.System<WGFlatpackResaleSystem>().ResalePrice(found), Is.Null,
                "A flatpack nobody bought should keep its normal price.");
            var turretPrice = server.System<WGFlatpackPriceSystem>().TurretPrice(server.EntMan.GetComponent<FlatpackComponent>(found).Entity);
            Assert.That(turretPrice, Is.Not.Null, "The Pinhole flatpack should unpack into a priced turret.");
            Assert.That(pricing.GetPrice(found), Is.EqualTo(turretPrice!.Value).Within(0.01),
                "A found turret flatpack should keep FlatpackPrices' turret price.");

            var bought = server.EntMan.SpawnAttachedTo(Flatpack, map.GridCoords);
            server.EntMan.AddComponent<VendingMachinePurchaseComponent>(bought).OriginalPurchasePrice = 750;
            Assert.That(pricing.GetPrice(bought), Is.EqualTo(600).Within(0.01),
                "A bought flatpack, turret or not, should resell for 80% of what was paid.");

            // A high-market console pays 1.25x; the bought flatpack's share of that bonus is held back, the found one's isn't.
            var goods = new HashSet<EntityUid> { found, bought };
            var sale = new WGPalletSaleEvent(goods, map.Grid, Modifier: 1.25);
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref sale);
            Assert.That(sale.Cut, Is.EqualTo(150).Within(0.01),
                "A sale console's market bonus shouldn't lift a bought flatpack above 80% of what was paid.");

            var lowSale = new WGPalletSaleEvent(goods, map.Grid, Modifier: 0.85);
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref lowSale);
            Assert.That(lowSale.Cut, Is.Zero, "A low-market console shouldn't hold anything back.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BargainFlatpackResellsForEightyPercentOfWhatWasPaid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            const double paid = 500;
            var entMan = server.EntMan;
            var pricing = server.System<PricingSystem>();

            // Bought below list price on a commanded ship: the shop records what was paid and marks the bargain.
            var bought = entMan.SpawnAttachedTo(Flatpack, map.GridCoords);
            entMan.AddComponent<VendingMachinePurchaseComponent>(bought).OriginalPurchasePrice = paid;
            server.System<WGShipServiceSystem>().MarkBargainGoods(bought, paid * 2, paid);
            Assert.That(entMan.TryGetComponent<WGBargainComponent>(bought, out var bargain) && bargain.Discount > 0, Is.True,
                "A flatpack bought below list price should be marked as a bargain.");

            Assert.That(pricing.GetPrice(bought), Is.EqualTo(paid * 0.8).Within(0.01),
                "A bargain flatpack should appraise at 80% of what was paid, without the bargain taken off again.");
            Assert.That(pricing.GetPriceWithVendingDiscount(bought, map.Grid), Is.EqualTo(paid * 0.8).Within(0.01),
                "A bargain flatpack should sell for 80% of what was paid, without the bargain taken off again.");

            var built = entMan.GetComponent<FlatpackComponent>(bought).Entity!.Value;
            var turretPrice = server.System<WGFlatpackPriceSystem>().TurretPrice(built);
            Assert.That(pricing.GetUndiscountedPrice(bought), Is.EqualTo(turretPrice!.Value).Within(0.01),
                "Repairs and value caps should still go by the flatpack's own price.");

            // Unpacked, the turret keeps the bargain and resells for no more than the flatpack would have.
            var turret = entMan.SpawnAttachedTo(built, map.GridCoords);
            var unpacked = new WGFlatpackUnpackedEvent(turret);
            entMan.EventBus.RaiseLocalEvent(bought, ref unpacked);
            Assert.That(entMan.HasComponent<WGBargainComponent>(turret), Is.True,
                "A bargain flatpack's turret should carry the bargain.");
            Assert.That(pricing.GetPrice(turret), Is.GreaterThan(0).And.LessThanOrEqualTo(paid * 0.8 + 0.01),
                "A bargain flatpack's turret should resell for its share of what was paid, not nothing and not more.");
        });

        await pair.CleanReturnAsync();
    }
}
