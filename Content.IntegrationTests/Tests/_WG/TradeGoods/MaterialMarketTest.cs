#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._NF.Market.Components;
using Content.Server._NF.Market.Systems;
using Content.Server._WG.Encounters;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.Cargo.Systems;
using Content.Server.Stack;
using Content.Server.Station.Systems;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.CrateMachine.Components;
using Content.Shared._NF.Market.Events;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Maps;
using Content.Shared.Materials;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.TradeGoods;

/// <summary>Materials trade through station stock: sales land at once, prices follow supply and freighters refill it.</summary>
[TestFixture]
[TestOf(typeof(MarketSystem))]
public sealed class MaterialMarketTest
{
    private const string Steel = "SheetSteel1";
    private const string Plasma = "SheetPlasma1";

    /// <summary>A station on its own grid with a cargo market.</summary>
    internal static (EntityUid Station, EntityUid Grid) Market(IEntityManager entMan, TestMapData map)
    {
        var grid = TradeTestWorld.Grid(entMan, map, new Vector2(0f, 80f), "WG test market");
        var station = entMan.Spawn();
        entMan.EnsureComponent<StationDataComponent>(station);
        entMan.System<StationSystem>().AddGridToStation(station, grid);
        entMan.EnsureComponent<CargoMarketDataComponent>(station);
        return (station, grid);
    }

    internal static EntityUid Stack(IEntityManager entMan, EntityUid grid, string proto, int count)
    {
        var stack = entMan.SpawnAttachedTo(proto, new EntityCoordinates(grid, 0.5f, 0.5f));
        entMan.System<StackSystem>().SetCount(stack, count);
        return stack;
    }

    /// <summary>Full stacks of a material, since a stack holds at most 100.</summary>
    internal static HashSet<EntityUid> Stacks(IEntityManager entMan, EntityUid grid, string proto, int stacks)
    {
        var spawned = new HashSet<EntityUid>();
        for (var i = 0; i < stacks; i++)
        {
            spawned.Add(Stack(entMan, grid, proto, 100));
        }

        return spawned;
    }

    internal static void Sell(IEntityManager entMan, EntityUid grid, HashSet<EntityUid> sold)
    {
        var ev = new EntitySoldEvent(sold, grid);
        entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
    }

    private static void Reprice(IEntityManager entMan, EntityUid station)
    {
        entMan.System<MarketSystem>().WgReprice((station, entMan.GetComponent<CargoMarketDataComponent>(station)));
    }

    [Test]
    public async Task SoldMaterialsReachTheConsoleAtOnceAndStay()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var (station, grid) = Market(entMan, map);
            Sell(entMan, grid, Stacks(entMan, grid, Steel, 20));
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.EqualTo(2000), "A sale should land in the station's stock.");

            Reprice(entMan, station);
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.EqualTo(2000), "Repricing shouldn't touch the stock.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StationsUseUpWhatTheyHold()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<MarketSystem>();

        await server.WaitAssertion(() =>
        {
            var (station, grid) = Market(entMan, map);
            var data = new Entity<CargoMarketDataComponent>(station, entMan.GetComponent<CargoMarketDataComponent>(station));
            var halfLife = entMan.System<WGTradeMarketSystem>().Profile(null).MaterialHalfLife;
            Sell(entMan, grid, Stacks(entMan, grid, Steel, 20));

            market.WgConsume(data, halfLife);
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.EqualTo(1000).Within(1), "A half-life should use up half the stock.");
            Assert.That(entMan.GetComponent<WGMaterialPriceLagComponent>(station).Pending, Is.Empty, "Use isn't a trade, so it shouldn't wait to reach prices.");

            // Steps too small to use a whole unit still add up.
            for (var i = 0; i < 1800; i++)
            {
                market.WgConsume(data, halfLife / 1800);
            }

            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.EqualTo(500).Within(5), "Small steps should use up the same as one big one.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PalletPayFollowsSupplyAndWalksDownTheCurve()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<MarketSystem>();
        var pricing = entMan.System<PricingSystem>();

        await server.WaitAssertion(() =>
        {
            var (station, grid) = Market(entMan, map);
            var small = Stack(entMan, grid, Steel, 1);
            var premium = market.WgPalletAdjustment(small, grid);
            Assert.That(premium, Is.GreaterThan(0.0), "A station with none should pay over value.");
            Assert.That(market.WgPalletAdjustment(small, grid), Is.EqualTo(premium), "An appraisal and a sale in one tick should agree.");

            // A sale walks the curve: by the 60th stack this tick the station is past a glut.
            var glut = Stacks(entMan, grid, Steel, 60).ToList();
            var adjustments = glut.Select(stack => market.WgPalletAdjustment(stack, grid)).ToList();
            var value = pricing.GetPrice(glut[^1]);
            var profile = entMan.System<WGTradeMarketSystem>().Profile(null);
            Assert.That(adjustments[0], Is.GreaterThan(adjustments[^1]), "Later stacks in a sale should fetch less.");
            Assert.That(value + adjustments[^1], Is.EqualTo(value * profile.MaterialPayMin).Within(value * 0.01));

            var cash = entMan.SpawnAttachedTo("SpaceCash1000", new EntityCoordinates(grid, 0.5f, 0.5f));
            Assert.That(market.WgPalletAdjustment(cash, grid), Is.Zero, "Cash is not a material.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public void TheCurvesFallThroughFullValueAtTheTarget()
    {
        var profile = new WGTradeMarketPrototype();
        Assert.Multiple(() =>
        {
            Assert.That(MarketSystem.WgPayFactor(profile, 0.0), Is.EqualTo(profile.MaterialPayMax).Within(0.001f));
            Assert.That(MarketSystem.WgPayFactor(profile, 1.0), Is.EqualTo(1f).Within(0.001f));
            Assert.That(MarketSystem.WgPayFactor(profile, 100.0), Is.EqualTo(profile.MaterialPayMin).Within(0.001f));
            Assert.That(MarketSystem.WgChargeFactor(profile, 0.0), Is.EqualTo(profile.MaterialChargeMax).Within(0.001f));
            Assert.That(MarketSystem.WgChargeFactor(profile, 100.0), Is.EqualTo(profile.MaterialChargeMin).Within(0.001f));
        });
    }

    /// <summary>Selling a lot and buying it back must lose money at the tightest pallet and console pair on any station.</summary>
    [Test]
    public async Task SellingAndBuyingBackNeverProfits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            const float pallet = 1.25f;
            const float console = 1.5f;
            var profile = protoMan.Index(WGTradeMarketSystem.DefaultProfile);
            for (var sold = 0.05; sold <= 10.0; sold += 0.05)
            {
                // A lot sold from empty fetches its midpoint rate, and buys back at the rate its stock leaves.
                var pays = pallet * MarketSystem.WgPayFactor(profile, sold / 2.0);
                var charges = console * MarketSystem.WgChargeFactor(profile, sold);
                Assert.That(pays, Is.LessThan(charges), $"A lot of {sold}x the target sold back at a profit.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A home station of a faction and a plain one, each with a lathe that prints ship vouchers, so the first keeps half of
    /// what it is sold.
    /// </summary>
    private static async Task<(EntityUid Station, EntityUid Grid, EntityUid Plain, EntityUid PlainGrid)> FactionAndPlain(TestPair pair)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        (EntityUid Station, EntityUid Grid) home = default;
        (EntityUid Station, EntityUid Grid) plain = default;
        await server.WaitPost(() =>
        {
            home = Market(entMan, map);
            plain = Market(entMan, map);
            entMan.System<MetaDataSystem>().SetEntityName(home.Station, server.ProtoMan.Index<GameMapPrototype>("Hokkaido").MapName);
            FactionStockTest.Lathe(server, home.Grid);
            FactionStockTest.Lathe(server, plain.Grid);
        });

        // The contractors' homes are looked up again after a couple of seconds.
        await pair.RunSeconds(3f);
        return (home.Station, home.Grid, plain.Station, plain.Grid);
    }

    /// <summary>
    /// Sales, freight stops, buy-outs and time, in both orders, leave a faction's pallet paying what one that keeps nothing
    /// pays.
    /// </summary>
    [Test]
    public async Task AFactionPalletPaysAsIfItKeptNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var market = entMan.System<MarketSystem>();
        var (station, grid, plain, plainGrid) = await FactionAndPlain(pair);
        var goods = new List<EntProtoId> { Steel };
        var target = 0;
        var unit = 0.0;

        await server.WaitPost(() =>
        {
            var single = Stack(entMan, grid, Steel, 1);
            unit = entMan.System<PricingSystem>().GetPrice(single);
            target = (int) (entMan.System<WGTradeMarketSystem>().Profile(null).MaterialStockTarget / unit);
            entMan.DeleteEntity(single);
        });

        double Kept() => entMan.GetComponent<WGMaterialPriceLagComponent>(station).Kept.GetValueOrDefault(Steel);

        // Each step runs on both stations. The next tick prices one more stack at each, as a tick's sales are priced together.
        async Task Step(string name, Action<EntityUid, EntityUid> act)
        {
            await server.WaitPost(() =>
            {
                act(station, grid);
                act(plain, plainGrid);
            });
            await pair.RunTicksSync(1);
            await server.WaitAssertion(() =>
            {
                var next = Stack(entMan, grid, Steel, 100);
                var plainNext = Stack(entMan, plainGrid, Steel, 100);
                Assert.That(market.WgPalletAdjustment(next, grid), Is.EqualTo(market.WgPalletAdjustment(plainNext, plainGrid)).Within(1.0),
                    $"The faction's pallet pays something else after: {name}.");
                entMan.DeleteEntity(next);
                entMan.DeleteEntity(plainNext);
            });
            await pair.RunTicksSync(1);
        }

        void Sale(EntityUid _, EntityUid pad) => FactionStockTest.Sale(entMan, pad, Stacks(entMan, pad, Steel, target / 100));
        void Freight(EntityUid _, EntityUid pad) => market.WgRestock(pad, 0.5f, goods);
        void HalfLife(EntityUid at, EntityUid _)
        {
            market.WgConsume((at, entMan.GetComponent<CargoMarketDataComponent>(at)), entMan.System<WGTradeMarketSystem>().Profile(null).MaterialHalfLife);
        }

        // Both sell what the faction's shelf holds. Half a unit under it, as the draw rounds up.
        async Task BuyOut(string name)
        {
            var units = TradeTestWorld.Stock(entMan, station, Steel);
            Assert.That(units, Is.GreaterThan(0));
            await Step(name, (_, pad) => market.WgDraw(pad, goods, (float) ((units - 0.5) * unit)));
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.Zero);
        }

        await Step("a sale", Sale);
        Assert.That(Kept(), Is.EqualTo(target / 100 * 50).Within(1.0), "The faction should have kept half.");
        await Step("freight after a sale", Freight);
        await BuyOut("a buy-out after freight");
        await Step("freight after a buy-out", Freight);

        var before = Kept();
        await Step("a half-life", HalfLife);
        Assert.That(Kept(), Is.EqualTo(before / 2.0).Within(1.0), "The kept half should wear off as the shelf does.");

        await BuyOut("a second buy-out");
        await Step("freight before a sale", Freight);
        await Step("a sale after freight", Sale);

        await pair.CleanReturnAsync();
    }

    /// <summary>Buying out a glutted faction station and selling it all back in lots loses money, half kept each time.</summary>
    [Test]
    public async Task BuyingOutAFactionStationAndSellingBackNeverProfits()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var market = entMan.System<MarketSystem>();
        var pricing = entMan.System<PricingSystem>();
        var (station, grid, _, _) = await FactionAndPlain(pair);
        const double pallet = 1.25;
        const double console = 1.5;
        const int lots = 5;
        const int lot = 10;
        var spent = 0.0;
        var earned = 0.0;

        await server.WaitAssertion(() =>
        {
            // About three times the target, where the console is cheapest, and none of it kept from a sale here.
            Sell(entMan, grid, Stacks(entMan, grid, Steel, lots * lot));
            Reprice(entMan, station);
            entMan.GetComponent<WGMaterialPriceLagComponent>(station).Pending.Clear();
            Reprice(entMan, station);
            var stock = entMan.GetComponent<CargoMarketDataComponent>(station).MarketDataList.First(entry => entry.Prototype == Steel);
            spent = stock.Price * stock.Quantity * console;
            Assert.That(stock.Quantity, Is.EqualTo(lots * lot * 100).Within(5));
            market.WgDraw(grid, new List<EntProtoId> { Steel }, 1e9f);
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.Zero);
        });

        for (var i = 0; i < lots; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() =>
            {
                var goods = Stacks(entMan, grid, Steel, lot);
                earned += goods.Sum(stack => pricing.GetPrice(stack) + market.WgPalletAdjustment(stack, grid)) * pallet;
                FactionStockTest.Sale(entMan, grid, goods);
            });
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGMaterialPriceLagComponent>(station).Kept.GetValueOrDefault(Steel), Is.EqualTo(lots * lot * 50).Within(5.0));
            Assert.That(earned, Is.GreaterThan(0.0));
            Assert.That(earned, Is.LessThan(spent), "A station's stock was bought and sold back at a profit.");
        });

        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task FreightRestocksEverydayMaterialsUpToTheTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<MarketSystem>();

        await server.WaitAssertion(() =>
        {
            var (station, grid) = Market(entMan, map);
            var profile = entMan.System<WGTradeMarketSystem>().Profile(null);
            var target = (int) (profile.MaterialStockTarget / entMan.System<PricingSystem>().GetPrice(Stack(entMan, grid, Steel, 1)));

            Assert.That(market.WgRestock(grid, profile.FreightRestock), Is.True);
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.EqualTo((int) (target * profile.FreightRestock)).Within(1));
            Assert.That(TradeTestWorld.Stock(entMan, station, Plasma), Is.Zero, "Freight should leave precious materials to miners.");

            market.WgRestock(grid, profile.FreightRestock);
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.EqualTo(target).Within(1), "Freight should top up to the target and stop.");
            // Rounding can leave a material a unit short of the target after two stops.
            market.WgRestock(grid, profile.FreightRestock);
            Assert.That(market.WgRestock(grid, profile.FreightRestock), Is.False, "A full station should take nothing.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MaterialsCountAsCargoAndCashDoesNot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid ship = default;
        var value = 0;

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            ship = TradeTestWorld.Grid(entMan, map, new Vector2(0f, 120f), "WG test miner", 4);
            entMan.SpawnAttachedTo("SpaceCash1000", new EntityCoordinates(ship, 0.5f, 0.5f));
            var ev = new WGCargoValueQueryEvent(ship);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            Assert.That(ev.Value, Is.Zero, "Cash is not cargo.");
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            ship = TradeTestWorld.Grid(entMan, map, new Vector2(0f, 140f), "WG test laden miner", 4);
            value = (int) entMan.System<PricingSystem>().GetPrice(Stack(entMan, ship, Plasma, 100));
            var ev = new WGCargoValueQueryEvent(ship);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            Assert.That(ev.Value, Is.EqualTo(value).Within(1), "Loose sheets should count as cargo.");

            var silo = entMan.SpawnAttachedTo("MachineMaterialSilo", new EntityCoordinates(ship, 1.5f, 0.5f));
            Assert.That(entMan.System<SharedMaterialStorageSystem>().TryChangeMaterialAmount(silo, "Plasma", 1000), Is.True);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var ev = new WGCargoValueQueryEvent(ship);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            Assert.That(ev.Value, Is.EqualTo(value + 200).Within(1), "Stored materials should count as cargo.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A market station with a console and a pallet on a market map, as the Market app and carts see one.</summary>
    private static (EntityUid Station, EntityUid Grid, EntityUid Console) Trading(IEntityManager entMan, TestMapData map)
    {
        entMan.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
        var (station, grid) = Market(entMan, map);
        var console = entMan.SpawnAttachedTo("ComputerMarketConsoleNFNormal", new EntityCoordinates(grid, 0.5f, 0.5f));
        entMan.SpawnAttachedTo("ComputerPalletConsoleNFNormalMarket", new EntityCoordinates(grid, 0.5f, 0.5f));
        return (station, grid, console);
    }

    [Test]
    public async Task TheAppCopesWithMaterialsNobodyStocks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var cartridge = entMan.System<WGMarketCartridgeSystem>();

        await server.WaitAssertion(() =>
        {
            var (station, grid, _) = Trading(entMan, map);
            var pda = entMan.SpawnAttachedTo(null, map.GridCoords);

            var empty = cartridge.BuildState(pda).Materials.First(material => material.Good == "steel");
            Assert.That(empty.BestPay, Is.GreaterThan(0.0), "A pallet should still quote a material nobody stocks.");
            Assert.That(empty.Cheapest, Is.Zero);
            Assert.That(empty.CheapestStation, Is.Empty);

            entMan.System<MarketSystem>().WgRestock(grid, 0.5f);
            Reprice(entMan, station);
            var stocked = cartridge.BuildState(pda).Materials.First(material => material.Good == "steel");
            Assert.That(stocked.Cheapest, Is.GreaterThan(0.0));
            Assert.That(stocked.Stock, Is.GreaterThan(0));
            Assert.That(stocked.CheapestStation, Is.EqualTo("WG test market"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABuyOnlyStationIsNeverListedAsStock()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var cartridge = entMan.System<WGMarketCartridgeSystem>();

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
            var (station, grid) = Market(entMan, map);
            entMan.SpawnAttachedTo("ComputerPalletConsoleNFHighMarket", new EntityCoordinates(grid, 0.5f, 0.5f));
            entMan.System<MarketSystem>().WgRestock(grid, 0.5f);
            Reprice(entMan, station);
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.GreaterThan(0));

            var steel = cartridge.BuildState(entMan.SpawnAttachedTo(null, map.GridCoords)).Materials.First(material => material.Good == "steel");
            Assert.That(steel.BestPayStation, Is.EqualTo("WG test market"), "A pallet with no console should still be listed as a sale.");
            Assert.That(steel.Cheapest, Is.Zero);
            Assert.That(steel.CheapestStation, Is.Empty, "Stock with no console to buy it from shouldn't be listed.");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("/Maps/_NF/POI/cargodepot.yml")]
    [TestCase("/Maps/_NF/POI/cargodepotalt.yml")]
    [TestCase("/Maps/_WG/Asf/lantern.yml")]
    public async Task EveryPalletStopSellsBackWhatItBuys(string path)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var loader = entMan.System<MapLoaderSystem>();
        var transform = entMan.System<SharedTransformSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath(path), out var loaded, offset: new Vector2(0f, 200f)), Is.True);
            var grid = loaded!.Value.Owner;
            EntityUid? console = null;
            EntityUid? machine = null;
            var consoles = entMan.AllEntityQueryEnumerator<MarketConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == grid)
                    console = uid;
            }

            var machines = entMan.AllEntityQueryEnumerator<CrateMachineComponent, TransformComponent>();
            while (machines.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == grid)
                    machine = uid;
            }

            Assert.That(console, Is.Not.Null, "A pallet stop needs a market console.");
            Assert.That(machine, Is.Not.Null, "A market console needs a crate machine.");
            var distance = (transform.GetWorldPosition(console!.Value) - transform.GetWorldPosition(machine!.Value)).Length();
            Assert.That(distance, Is.LessThanOrEqualTo(entMan.GetComponent<MarketConsoleComponent>(console.Value).MaxCrateMachineDistance));
            entMan.DeleteEntity(grid);
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("CargoDepot")]
    [TestCase("CargoDepotAlt")]
    [TestCase("WGAsfLantern")]
    [TestCase("TSFMCIndustry")]
    public async Task StationsWithPalletsHaveACargoMarket(string gameMap)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var stationProto = server.ProtoMan.Index<GameMapPrototype>(gameMap).Stations[gameMap].StationPrototype;

        Assert.That(server.ProtoMan.Index<EntityPrototype>(stationProto).TryComp<CargoMarketDataComponent>(out _, server.EntMan.ComponentFactory),
            $"{gameMap} sells materials outside the market.");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CartsStayPartOfTheStock()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<MarketSystem>();

        await server.WaitAssertion(() =>
        {
            var (station, grid, console) = Trading(entMan, map);
            market.WgRestock(grid, 0.5f);
            Reprice(entMan, station);
            double Pays() => market.WgQuotes().First(quote => quote.Good == Steel).Pays;
            var before = Pays();
            var quantity = TradeTestWorld.Stock(entMan, station, Steel);

            var buyer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.EnsureComponent<BankAccountComponent>(buyer);
            var carting = new MarketConsoleCartMessage(quantity, Steel, false) { Actor = buyer };
            entMan.EventBus.RaiseLocalEvent(console, carting);
            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.Zero, "The whole stock should be in the cart.");
            Assert.That(Pays(), Is.EqualTo(before).Within(0.001), "Carting stock shouldn't raise what the pallet pays.");

            var cart = entMan.GetComponent<MarketConsoleComponent>(console).CartDataList;
            var calm = cart[0].Price;
            Sell(entMan, grid, Stacks(entMan, grid, Steel, 20));
            Reprice(entMan, station);
            entMan.GetComponent<WGMaterialPriceLagComponent>(station).Pending.Clear();
            Reprice(entMan, station);
            Assert.That(cart[0].Price, Is.LessThan(calm), "A cart shouldn't lock in an old price.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PricesFollowStockAfterADelay()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<MarketSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        await server.WaitAssertion(() =>
        {
            var (station, grid, _) = Trading(entMan, map);
            var profile = entMan.System<WGTradeMarketSystem>().Profile(null);
            market.WgRestock(grid, 0.5f);
            Reprice(entMan, station);
            WGMaterialQuote Quote() => market.WgQuotes().First(quote => quote.Good == Steel);
            var before = Quote();

            Sell(entMan, grid, Stacks(entMan, grid, Steel, 20));
            Reprice(entMan, station);
            Assert.That(Quote().Charges, Is.EqualTo(before.Charges).Within(0.001), "A sale shouldn't move the console's price yet.");
            Assert.That(Quote().Pays, Is.LessThan(before.Pays), "A pallet should cut its pay at once, or a split sale could be bought back at a profit.");

            var lag = entMan.GetComponent<WGMaterialPriceLagComponent>(station);
            Assert.That(lag.Pending, Has.Count.EqualTo(1), "Freight shouldn't wait, only the sale.");
            Assert.That(lag.Pending[0].Due - timing.CurTime, Is.InRange(profile.PriceDelayMin, profile.PriceDelayMax));

            lag.Pending.Clear();
            Reprice(entMan, station);
            Assert.That(Quote().Charges, Is.LessThan(before.Charges), "The console should catch up after the delay.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryMaterialGoodIsAPricedSingleStack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.EntMan.ComponentFactory;
        var pricing = server.EntMan.System<PricingSystem>();

        await server.WaitAssertion(() =>
        {
            var profile = protoMan.Index(WGTradeMarketSystem.DefaultProfile);
            Assert.That(profile.MaterialGoods, Is.Not.Empty);
            foreach (var good in profile.MaterialGoods)
            {
                var proto = protoMan.Index<EntityPrototype>(good);
                Assert.That(proto.TryComp<MaterialComponent>(out _, factory), Is.True, $"{good} isn't a material.");
                Assert.That(proto.TryComp<StackComponent>(out var stack, factory), Is.True, $"{good} isn't a stack.");
                Assert.That(protoMan.Index<StackPrototype>(stack!.StackTypeId).Spawn.Id, Is.EqualTo(good.Id), $"{good} isn't its stack's single unit.");
                Assert.That(pricing.GetEstimatedPrice(proto), Is.GreaterThan(0.0), $"{good} has no value.");
            }

            foreach (var good in profile.SupplyMaterials)
            {
                Assert.That(profile.MaterialGoods, Does.Contain(good), $"{good} opens in stock but doesn't trade through it.");
            }

            foreach (var manifest in protoMan.EnumeratePrototypes<WGEncounterManifestPrototype>())
            {
                foreach (var good in manifest.Materials)
                {
                    Assert.That(profile.MaterialGoods, Does.Contain(good), $"{manifest.ID} brings {good}, which doesn't trade through stock.");
                }
            }
        });

        await pair.CleanReturnAsync();
    }
}
