#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._NF.Market.Systems;
using Content.Server._NF.Shipyard.Components;
using Content.Server._WG.CargoSales;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Lathe;
using Content.Server.Power.Components;
using Content.Shared.Construction;
using Content.Shared.Lathe;
using Content.Shared.Maps;
using Content.Shared.Materials;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Research.Prototypes;
using Content.Shared.Research.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.TradeGoods;

/// <summary>Half of what a faction station buys pays for its ship vouchers, and never turns into material.</summary>
[TestFixture]
[TestOf(typeof(WGFactionStockSystem))]
public sealed class FactionStockTest
{
    private const string Steel = "SheetSteel1";
    private const string IronOre = "SteelOre1";
    private const string VoucherLathe = "SecurityTechFabCaelestinus";
    private const string Voucher = "ShipVoucherCaelestinusT0Recipe";

    /// <summary>Sells goods at a grid's pallet, as a pallet console does.</summary>
    internal static void Sale(IEntityManager entMan, EntityUid grid, HashSet<EntityUid> goods)
    {
        MaterialMarketTest.Sell(entMan, grid, goods);
        var sale = new WGPalletSaleEvent(goods, grid);
        entMan.EventBus.RaiseEvent(EventSource.Local, ref sale);
        foreach (var uid in goods)
        {
            entMan.DeleteEntity(uid);
        }
    }

    /// <summary>A powered lathe that prints ship vouchers without research.</summary>
    internal static Entity<LatheComponent> Lathe(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid grid, string proto = VoucherLathe)
    {
        var uid = server.EntMan.SpawnAttachedTo(proto, new EntityCoordinates(grid, 0.5f, 0.5f));
        server.System<SharedPowerReceiverSystem>().SetNeedsPower(uid, false);
        server.EntMan.GetComponent<ApcPowerReceiverComponent>(uid).Powered = true;
        return (uid, server.EntMan.GetComponent<LatheComponent>(uid));
    }

    /// <summary>What one print of a recipe costs on a lathe.</summary>
    private static Dictionary<ProtoId<MaterialPrototype>, int> Cost(Entity<LatheComponent> lathe, LatheRecipePrototype recipe)
    {
        return recipe.Materials.ToDictionary(pair => pair.Key,
            pair => SharedLatheSystem.AdjustMaterial(pair.Value, recipe.MaterialDiscountScale, lathe.Comp.FinalMaterialUseMultiplier));
    }

    [Test]
    public async Task AFactionStationKeepsHalfOfASale()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<MarketSystem>();
        EntityUid station = default, grid = default, plain = default, plainGrid = default;

        await server.WaitPost(() =>
        {
            (station, grid) = MaterialMarketTest.Market(entMan, map);
            (plain, plainGrid) = MaterialMarketTest.Market(entMan, map);
            entMan.System<MetaDataSystem>().SetEntityName(station, server.ProtoMan.Index<GameMapPrototype>("Hokkaido").MapName);
        });

        // The contractors' homes are looked up again after a couple of seconds.
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Sale(entMan, grid, MaterialMarketTest.Stacks(entMan, grid, Steel, 1));
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.EqualTo(100), "With no lathe to print vouchers the whole sale should stay on the shelf.");
            Assert.That(entMan.HasComponent<WGFactionStockComponent>(station), Is.False);

            Lathe(server, grid);
            Lathe(server, plainGrid);
            Sale(entMan, plainGrid, MaterialMarketTest.Stacks(entMan, plainGrid, Steel, 11));
            Sale(entMan, grid, MaterialMarketTest.Stacks(entMan, grid, Steel, 10));

            Assert.That(TradeTestWorld.Stock(entMan, plain, Steel), Is.EqualTo(1100), "A station of no faction should keep a sale on its shelf.");
            Assert.That(entMan.HasComponent<WGFactionStockComponent>(plain), Is.False);
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.EqualTo(600), "Half of a sale should reach the shelf.");
            var stock = entMan.GetComponent<WGFactionStockComponent>(station).Materials;
            Assert.That(stock.GetValueOrDefault("Steel"), Is.EqualTo(50000), "Half of a sale should reach the faction's stock.");

            // The next seller is paid by all that was sold, not by the half on the shelf.
            var next = market.WgPalletAdjustment(MaterialMarketTest.Stack(entMan, grid, Steel, 100), grid);
            var plainNext = market.WgPalletAdjustment(MaterialMarketTest.Stack(entMan, plainGrid, Steel, 100), plainGrid);
            Assert.That(next, Is.EqualTo(plainNext).Within(0.01), "The faction's half made the pallet pay more.");

            Sale(entMan, grid, MaterialMarketTest.Stacks(entMan, grid, IronOre, 2));
            Assert.That(stock.GetValueOrDefault("Steel"), Is.EqualTo(60000), "Ore should count as what it smelts into.");
            Assert.That(stock.ContainsKey("RawIron"), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The TSF's and PDV's own materials are kept at full pay and pay for a whole T0 voucher each.</summary>
    [Test]
    public async Task FactionMaterialsAreKeptAndSpent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<MarketSystem>();
        var lathes = entMan.System<LatheSystem>();
        var storage = entMan.System<SharedMaterialStorageSystem>();
        var research = entMan.System<SharedResearchSystem>();
        EntityUid station = default, grid = default;

        await server.WaitPost(() =>
        {
            (station, grid) = MaterialMarketTest.Market(entMan, map);
            entMan.System<MetaDataSystem>().SetEntityName(station, server.ProtoMan.Index<GameMapPrototype>("HeliosFortress").MapName);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            var lathe = Lathe(server, grid, "FactionLathe");
            foreach (var (good, material, voucher) in new[]
                     {
                         ("SheetPlastitanium1", "Plastitanium", "ShipVoucherTsfT0Recipe"),
                         ("SheetPdvComposite1", "PdvComposite", "ShipVoucherPdvT0Recipe"),
                     })
            {
                var goods = new HashSet<EntityUid> { MaterialMarketTest.Stack(entMan, grid, good, 40) };
                Assert.That(market.WgPalletAdjustment(goods.First(), grid), Is.Zero, $"{material} shouldn't trade on the stock curve.");
                Sale(entMan, grid, goods);

                var stock = entMan.GetComponent<WGFactionStockComponent>(station).Materials;
                Assert.That(stock.GetValueOrDefault(material), Is.EqualTo(2000), $"Half of the {material} should reach the faction's stock.");
                Assert.That(TradeTestWorld.Stock(entMan, station, good), Is.EqualTo(20), $"Half of the {material} should reach the shelf.");
                Assert.That(market.WgPalletAdjustment(MaterialMarketTest.Stack(entMan, grid, good, 40), grid), Is.Zero, $"{material} should pay the same after a sale.");

                var recipe = server.ProtoMan.Index<LatheRecipePrototype>(voucher);
                var cost = Cost(lathe, recipe);
                research.AddLatheRecipe(lathe, voucher);
                Assert.That(storage.GetMaterialAmount(lathe, material), Is.Zero);
                Assert.That(lathes.TryAddToQueue(lathe, recipe, 1, lathe.Comp), Is.True);
                Assert.That(lathes.TryStartProducing(lathe, lathe.Comp), Is.True, $"{voucher} should print from the stock alone.");
                Assert.That(stock.GetValueOrDefault(material), Is.EqualTo(2000 - cost[material]));
                lathes.FinishProducing(lathe);
            }

            Assert.That(Vouchers(entMan, grid), Is.EqualTo(2));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AVoucherSpendsTheStockFirstAndACancelledOneSpendsNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var lathes = entMan.System<LatheSystem>();
        var storage = entMan.System<SharedMaterialStorageSystem>();

        await server.WaitAssertion(() =>
        {
            var (station, grid) = MaterialMarketTest.Market(entMan, map);
            var lathe = Lathe(server, grid);
            var recipe = server.ProtoMan.Index<LatheRecipePrototype>(Voucher);
            var cost = Cost(lathe, recipe);
            Assert.That(lathes.CanProduce(lathe, recipe, 1, lathe.Comp), Is.False, "Precondition: the lathe is empty.");

            // The stock holds all of everything for one print but half the steel, which is in the lathe.
            var stock = entMan.EnsureComponent<WGFactionStockComponent>(station).Materials;
            foreach (var (material, amount) in cost)
            {
                stock[material] = amount;
            }

            var half = cost["Steel"] / 2;
            stock["Steel"] = cost["Steel"] - half;
            Assert.That(lathes.CanProduce(lathe, recipe, 1, lathe.Comp), Is.False, "Half the steel is missing.");
            Assert.That(storage.TryChangeMaterialAmount(lathe, "Steel", half + 100), Is.True);
            Assert.That(lathes.CanProduce(lathe, recipe, 1, lathe.Comp), Is.True, "The stock should count toward a ship voucher.");
            Assert.That(lathes.CanProduce(lathe, recipe, 2, lathe.Comp), Is.False);

            Assert.That(lathes.TryAddToQueue(lathe, recipe, 3, lathe.Comp), Is.True);
            Assert.That(lathes.TryStartProducing(lathe, lathe.Comp), Is.True);
            Assert.That(stock, Is.Empty, "The stock should pay first.");
            Assert.That(storage.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(100), "The lathe should cover only the rest.");

            // Enough for the two still queued, which are then cancelled while the power is out.
            foreach (var (material, amount) in cost)
            {
                stock[material] = amount * 2;
            }

            var off = new PowerChangedEvent(false, 0f);
            entMan.EventBus.RaiseLocalEvent(lathe, ref off);
            entMan.EventBus.RaiseLocalEvent(lathe, new LatheRecipeCancelMessage(lathe.Comp.Queue[0].Index));
            Assert.That(lathe.Comp.Queue, Is.Empty);
            Assert.Multiple(() =>
            {
                foreach (var (material, amount) in cost)
                {
                    Assert.That(stock.GetValueOrDefault(material), Is.EqualTo(amount * 2), $"A cancelled print spent the stock's {material}.");
                    Assert.That(storage.GetMaterialAmount(lathe, material), Is.EqualTo(material == "Steel" ? 100 : 0), $"The stock's {material} turned up in the lathe.");
                }
            });

            var on = new PowerChangedEvent(true, 0f);
            entMan.EventBus.RaiseLocalEvent(lathe, ref on);
            lathes.FinishProducing(lathe);
            Assert.That(Vouchers(entMan, grid), Is.EqualTo(1), "The print that was paid for should finish.");
            Assert.That(stock.GetValueOrDefault("Steel"), Is.EqualTo(cost["Steel"] * 2));

            // Nor does a lathe taken apart in the middle of a print give any of it back.
            Assert.That(lathes.TryAddToQueue(lathe, recipe, 1, lathe.Comp), Is.True);
            Assert.That(lathes.TryStartProducing(lathe, lathe.Comp), Is.True);
            Assert.That(storage.TryChangeMaterialAmount(lathe, "Steel", -100), Is.True);
            var materials = entMan.AllEntities<MaterialComponent>().Length;
            entMan.EventBus.RaiseLocalEvent(lathe, new MachineDeconstructedEvent());
            Assert.That(entMan.AllEntities<MaterialComponent>(), Has.Length.EqualTo(materials), "Stock came out of the lathe as sheets.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>How many ship vouchers lie on a grid.</summary>
    private static int Vouchers(IEntityManager entMan, EntityUid grid)
    {
        return entMan.AllEntities<ShipyardVoucherComponent>().Count(voucher => entMan.GetComponent<TransformComponent>(voucher).GridUid == grid);
    }

    /// <summary>A lathe on another grid, such as a docked ship's, can't spend the station's stock.</summary>
    [Test]
    public async Task ALatheElsewhereCantSpendTheStock()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var lathes = entMan.System<LatheSystem>();
        var faction = entMan.System<WGFactionStockSystem>();

        await server.WaitAssertion(() =>
        {
            var (station, grid) = MaterialMarketTest.Market(entMan, map);
            var (_, shipGrid) = MaterialMarketTest.Market(entMan, map);
            var home = Lathe(server, grid);
            var ship = Lathe(server, shipGrid);
            var recipe = server.ProtoMan.Index<LatheRecipePrototype>(Voucher);
            var stock = entMan.EnsureComponent<WGFactionStockComponent>(station).Materials;
            foreach (var (material, amount) in Cost(home, recipe))
            {
                stock[material] = amount;
            }

            Assert.That(faction.Stock(ship), Is.Empty);
            Assert.That(lathes.CanProduce(ship, recipe, 1, ship.Comp), Is.False, "A lathe off the station counted its stock.");
            Assert.That(lathes.TryAddToQueue(ship, recipe, 1, ship.Comp), Is.True);
            Assert.That(lathes.TryStartProducing(ship, ship.Comp), Is.False, "A lathe off the station spent its stock.");
            Assert.That(lathes.CanProduce(home, recipe, 1, home.Comp), Is.True, "Precondition: the stock covers a voucher on the station.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OtherRecipesLeaveTheStockAlone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var lathes = entMan.System<LatheSystem>();
        var storage = entMan.System<SharedMaterialStorageSystem>();
        var faction = entMan.System<WGFactionStockSystem>();

        await server.WaitAssertion(() =>
        {
            var (station, grid) = MaterialMarketTest.Market(entMan, map);
            var lathe = Lathe(server, grid);
            var recipe = lathes.GetAvailableRecipes(lathe, lathe.Comp)
                .Select(id => server.ProtoMan.Index(id))
                .First(r => !faction.IsShipVoucher(r.ID) && r.Materials.ContainsKey("Steel") && r.Entities.Count == 0 && r.Reagents.Count == 0);
            var cost = Cost(lathe, recipe);
            var stock = entMan.EnsureComponent<WGFactionStockComponent>(station).Materials;
            foreach (var (material, amount) in cost)
            {
                stock[material] = amount * 10;
            }

            Assert.That(lathes.CanProduce(lathe, recipe, 1, lathe.Comp), Is.False, $"{recipe.ID} counted the faction's stock.");
            Assert.That(lathes.TryAddToQueue(lathe, recipe, 1, lathe.Comp), Is.True);
            Assert.That(lathes.TryStartProducing(lathe, lathe.Comp), Is.False, $"{recipe.ID} printed from the faction's stock.");

            foreach (var (material, amount) in cost)
            {
                Assert.That(storage.TryChangeMaterialAmount(lathe, material, amount), Is.True);
            }

            Assert.That(lathes.TryStartProducing(lathe, lathe.Comp), Is.True);
            Assert.Multiple(() =>
            {
                foreach (var (material, amount) in cost)
                {
                    Assert.That(stock.GetValueOrDefault(material), Is.EqualTo(amount * 10), $"{recipe.ID} spent the faction's {material}.");
                    Assert.That(storage.GetMaterialAmount(lathe, material), Is.Zero);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A voucher that fails this could be turned into money, so its recipe is shut out of the stock.</summary>
    [Test]
    public async Task EveryPrintedShipVoucherIsWorthNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var factory = server.EntMan.ComponentFactory;
        var pricing = server.EntMan.System<PricingSystem>();
        var faction = server.EntMan.System<WGFactionStockSystem>();

        await server.WaitAssertion(() =>
        {
            var found = 0;
            Assert.Multiple(() =>
            {
                foreach (var recipe in server.ProtoMan.EnumeratePrototypes<LatheRecipePrototype>())
                {
                    if (recipe.Result is not { } result || !server.ProtoMan.TryIndex(result, out var product)
                        || !product.HasComp<ShipyardVoucherComponent>(factory))
                    {
                        Assert.That(faction.IsShipVoucher(recipe.ID), Is.False, $"{recipe.ID} makes no ship voucher.");
                        continue;
                    }

                    found++;
                    Assert.That(pricing.GetEstimatedPrice(product), Is.Zero, $"{product.ID} has a price.");
                    Assert.That(product.HasComp<CargoSellBlacklistComponent>(factory), Is.True, $"{product.ID} can be sold.");
                    Assert.That(product.HasComp<PhysicalCompositionComponent>(factory), Is.False, $"{product.ID} can be recycled.");
                    Assert.That(product.HasComp<MaterialComponent>(factory), Is.False, $"{product.ID} goes in a silo.");
                    Assert.That(faction.IsShipVoucher(recipe.ID), Is.True, $"{recipe.ID} can't use its faction's stock.");
                }
            });
            Assert.That(found, Is.GreaterThan(30));
        });

        await pair.CleanReturnAsync();
    }
}
