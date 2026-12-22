#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Server._NF.Market.Components;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.SectorControl.Systems;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.Cargo.Systems;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Station.Systems;
using Content.Shared._Crescent.Dispenser;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.TradeGoods;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Station.Components;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.TradeGoods;

/// <summary>Stations start stocked, vendors hold finite stock, and freighters run on their own schedule.</summary>
[TestFixture]
[TestOf(typeof(WGTradeSupplySystem))]
public sealed class StationSupplyTest
{
    private const string Vendor = "VendingMachineTraderTradeMall";
    private const string Fence = "WGVendingMachineFence";
    private const string Luxuries = "TradeGoodLuxuries";
    private const string Contraband = "WGTradeGoodContraband";
    private const string Medicine = "TradeGoodMedicalSupplies";
    private const string Steel = "SheetSteel1";

    /// <summary>A vendor on a grid at full stock of luxuries, repriced so its stock is finite.</summary>
    private static (EntityUid Vendor, VendingMachineInventoryEntry Entry) StockedVendor(IEntityManager entMan, EntityUid grid)
    {
        var vendor = entMan.SpawnAttachedTo(Vendor, new EntityCoordinates(grid, 0.5f, 0.5f));
        var market = entMan.System<WGTradeMarketSystem>();
        market.SetVendorStock(grid, Luxuries, market.Profile(grid).VendorStock);
        return (vendor, entMan.GetComponent<VendingMachineComponent>(vendor).Inventory[Luxuries]);
    }

    [Test]
    public async Task VendorsRunOutAndRestock()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var (_, entry) = StockedVendor(entMan, grid);
            var profile = market.Profile(grid);
            var full = profile.VendorStock;
            var kept = (int) MathF.Ceiling(profile.StockTarget * profile.ScarceLevel);
            Assert.That(entry.Amount, Is.EqualTo((uint) (full - kept)), "A trade vendor should sell what its station holds over the scarce level.");

            market.SetVendorStock(grid, Luxuries, 0);
            Assert.That(entry.Amount, Is.Zero);
            Assert.That(market.StationBuyQuotes(grid).ContainsKey(Luxuries), Is.False, "A sold-out good should drop off the app.");

            market.Row(grid, Luxuries).Inbound = kept;
            Assert.That(market.Deliver(grid, Luxuries, full), Is.EqualTo((float) kept), "A delivery should stop at what's owed.");
            Assert.That(entry.Amount, Is.Zero, "A station should keep what it holds up to the scarce level.");
            Assert.That(market.StationBuyQuotes(grid).ContainsKey(Luxuries), Is.False);

            market.Row(grid, Luxuries).Inbound = 1f;
            market.Deliver(grid, Luxuries, 5f);
            Assert.That(entry.Amount, Is.EqualTo(1u));
            Assert.That(market.StationBuyQuotes(grid).ContainsKey(Luxuries), Is.True);

            market.Row(grid, Luxuries).Inbound = full * 2f;
            market.Deliver(grid, Luxuries, full * 2f);
            Assert.That(entry.Amount, Is.EqualTo((uint) (full - kept)), "A delivery should stop at what the station can hold.");

            var fence = entMan.SpawnAttachedTo(Fence, map.GridCoords);
            market.SetVendorStock(grid, Luxuries, full);
            var contraband = entMan.GetComponent<VendingMachineComponent>(fence).Inventory[Contraband];
            Assert.That(contraband.Amount, Is.EqualTo(uint.MaxValue), "Contraband should never run out.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EachStationRollsItsOwnOpeningStock()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var profile = market.Profile(grid);
            Assert.That(market.VendorStock(grid, Luxuries), Is.EqualTo((int) profile.StockTarget), "A station outside the economy should open at its target.");

            entMan.EnsureComponent<WGTradeStationComponent>(grid).Id = "CargoDepot";
            entMan.SpawnAttachedTo(Vendor, map.GridCoords);
            var goods = market.StockedGoods(grid).Where(good => good != Luxuries).ToList();
            var stocks = goods.ConvertAll(good => market.VendorStock(grid, good));

            Assert.That(stocks, Is.All.InRange(
                (int) System.MathF.Floor(profile.StockTarget * profile.VendorStockStartMin),
                (int) System.MathF.Ceiling(profile.StockTarget * profile.VendorStockStartMax)));
            Assert.That(stocks.Distinct().Count(), Is.GreaterThan(1), "Each good should roll its own stock.");
            Assert.That(goods.ConvertAll(good => market.VendorStock(grid, good)), Is.EqualTo(stocks), "A stock should only roll once.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StationsStartFull()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var profile = entMan.System<WGTradeMarketSystem>().Profile(null);
            var config = server.ProtoMan.Index<GameMapPrototype>("CargoDepot").Stations["CargoDepot"];
            var station = entMan.System<StationSystem>().InitializeNewStation(config, new[] { map.Grid.Owner }, "WG test depot");
            var value = entMan.System<PricingSystem>().GetEstimatedPrice(server.ProtoMan.Index<EntityPrototype>(Steel));

            Assert.That(TradeTestWorld.Stock(entMan, station, Steel), Is.EqualTo((int) (profile.MaterialStockTarget / value)).Within(1),
                "A station should open with a full stock of everyday materials.");
            Assert.That(TradeTestWorld.Stock(entMan, station, "SheetPlasma1"), Is.Zero, "Precious materials should only come from miners.");
            entMan.DeleteEntity(station);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AStationsVendorsShareOneStock()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var (_, first) = StockedVendor(entMan, grid);
            var (_, second) = StockedVendor(entMan, grid);
            var full = (uint) market.Profile(grid).VendorStock;
            var sold = (uint) market.ForSale(grid, Luxuries);
            Assert.That(first.Amount, Is.EqualTo(sold));
            Assert.That(second.Amount, Is.EqualTo(sold));

            var crate = entMan.SpawnAttachedTo(Luxuries, map.GridCoords);
            entMan.AddComponent<VendingMachinePurchaseComponent>(crate);
            Assert.That(market.VendorStock(grid, Luxuries), Is.EqualTo((int) full - 1), "A purchase should come off the station's stock.");
            Assert.That(first.Amount, Is.EqualTo(sold - 1), "Every vendor should show the shared stock.");
            Assert.That(second.Amount, Is.EqualTo(sold - 1), "Every vendor should show the shared stock.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADryStationPaysTheTopRateAndFillsItsShelves()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();
        var rushes = entMan.System<WGTradeRushSystem>();

        await server.WaitAssertion(() =>
        {
            // The Trade Mall's chute doesn't list what its own vendor sells; Baikal's sets the rate.
            var chute = TradeTestWorld.MarketChute(entMan, map);
            var grid = map.Grid.Owner;
            var (far, payer) = TradeTestWorld.Station(entMan, map, new Vector2(0f, 60f), "WG test payer", "CargoChuteBaikal");
            var vendor = entMan.SpawnAttachedTo(Vendor, map.GridCoords);
            var shelf = entMan.GetComponent<VendingMachineComponent>(vendor).Inventory[Luxuries];
            var profile = market.Profile(grid);
            var start = (int) MathF.Ceiling(profile.StockTarget * profile.ScarceLevel);

            market.SetVendorStock(grid, Luxuries, start + 1);
            Assert.That(shelf.Amount, Is.EqualTo(1u), "A vendor should sell what its station holds over the scarce level.");

            market.SetVendorStock(grid, Luxuries, start);
            Assert.That(market.Quote(chute, Luxuries), Is.Null, "A chute shouldn't take a good its shelves aren't scarce of.");
            Assert.That(shelf.Amount, Is.Zero, "A vendor shouldn't sell its station into a shortage.");

            market.SetVendorStock(grid, Luxuries, start - 1);
            var quote = market.Quote(chute, Luxuries)!.Value;
            Assert.That(quote.Reason, Is.EqualTo((LocId) "wg-trade-reason-restock"));
            Assert.That(quote.Base, Is.EqualTo(market.Quote(payer, Luxuries)!.Value.Base), "A dry station should pay the best listed rate.");

            Assert.That(shelf.Amount, Is.Zero, "A dry station should keep what it has, or a crate sold to it could be bought back for less.");

            var crate = TradeTestWorld.Hauled(entMan, far, map.GridCoords, Luxuries);
            Assert.That(market.TakesToRestock(chute, crate), Is.True);

            var rush = rushes.Start(new ProtoId<WGTradeRushPrototype>("WGTradeRushLuxuries"));
            Assert.That(rush!.Grid, Is.EqualTo(grid), "An order should go to the station scarce of its goods.");

            market.Sell(chute, crate, entMan.SpawnAttachedTo(null, map.GridCoords), quote.Amount);
            Assert.That(market.VendorStock(grid, Luxuries), Is.EqualTo(start), "A delivery should go on the shelf.");
            Assert.That(shelf.Amount, Is.Zero, "The crate that ends a shortage shouldn't be for sale.");
            Assert.That(market.Quote(chute, Luxuries), Is.Not.Null, "An open order keeps taking its goods once the shortage ends.");
            Assert.That(market.Unlisted(grid, entMan.GetComponent<DispenserComponent>(chute)), Does.Contain(Luxuries),
                "A good only an order takes should still be on the chute's price list.");

            // Past the shortage the vendor sells again, so the order pays no more than the vendor charges.
            market.SetVendorStock(grid, Luxuries, start + 1);
            Assert.That(market.Quote(chute, Luxuries)!.Value.Amount, Is.LessThan(market.BuyQuote(vendor, Luxuries)!.Value.Amount),
                "A station selling a good shouldn't pay more for it than its vendor charges.");

            rushes.Clear();
            Assert.That(market.Quote(chute, Luxuries), Is.Null, "A filled shelf should stop taking crates.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A shortage that one crate would end keeps taking crates to the refill level, and sells none of them meanwhile.</summary>
    [Test]
    public async Task AShortageTakesCratesToTheRefillLevel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();

        await server.WaitAssertion(() =>
        {
            entMan.System<WGTradeRushSystem>().Clear();
            var chute = TradeTestWorld.MarketChute(entMan, map);
            var dispenser = entMan.GetComponent<DispenserComponent>(chute);
            var grid = map.Grid.Owner;
            TradeTestWorld.Station(entMan, map, new Vector2(0f, 60f), "WG test payer", "CargoChuteBaikal");
            entMan.SpawnAttachedTo(Vendor, map.GridCoords);
            var profile = market.Profile(grid);
            var scarce = (int) MathF.Ceiling(profile.StockTarget * profile.ScarceLevel);
            var full = (int) MathF.Ceiling(profile.StockTarget * profile.RefillLevel);

            market.SetVendorStock(grid, Luxuries, scarce - 1);
            Assert.That(market.RefillLeft(grid, dispenser, Luxuries), Is.EqualTo(full - scarce + 1));

            for (var stock = scarce; stock < full; stock++)
            {
                Assert.That(market.Quote(chute, Luxuries), Is.Not.Null, $"The chute stopped buying at {stock - 1} crates.");
                market.AddStock(grid, Luxuries, 1f);
                Assert.That(market.ForSale(grid, Luxuries), Is.Zero, $"The vendor sold from a shelf of {stock} still being refilled.");
            }

            market.AddStock(grid, Luxuries, 1f);
            Assert.That(market.Quote(chute, Luxuries), Is.Null, "A refilled shelf should stop taking crates.");
            Assert.That(market.RefillLeft(grid, dispenser, Luxuries), Is.Null);
            Assert.That(market.ForSale(grid, Luxuries), Is.EqualTo(full - scarce));

            // Bought back down to the scarce level, it is not short again.
            market.AddStock(grid, Luxuries, scarce - full);
            Assert.That(market.Quote(chute, Luxuries), Is.Null, "Buying a shelf down shouldn't open a shortage.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A good on no such manifest would run out for good at a quiet server.</summary>
    [Test]
    public async Task EveryVendorGoodComesByFreightAtAnyPlayerCount()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.EntMan.ComponentFactory;

        await server.WaitAssertion(() =>
        {
            var carried = protoMan.EnumeratePrototypes<WGEncounterPrototype>()
                .Where(encounter => encounter.Freight && encounter.MinPlayers == 0)
                .SelectMany(encounter => encounter.Manifests)
                .SelectMany(manifest => protoMan.Index(manifest).Crates)
                .Select(crate => crate.Id)
                .ToHashSet();
            var contraband = protoMan.Index(WGTradeMarketSystem.DefaultProfile).ContrabandGoods;

            foreach (var pack in new[] { "TraderBaikal", "TraderTradeMall", "TraderDepot", "TraderDepotAlt" })
            {
                foreach (var good in protoMan.Index<VendingMachineInventoryPrototype>(pack).StartingInventory.Keys)
                {
                    if (protoMan.Index<EntityPrototype>(good).TryComp<WGTradeOriginComponent>(out _, factory) && !contraband.Contains(good))
                        Assert.That(carried, Does.Contain(good), $"{pack} sells {good}, but no freighter brings it at any player count.");
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FreightRunsOutsideTheStorytellersCap()
    {
        // Dirty: the test makes its map the sector map in a round, so the pair needs a round restart before reuse.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var scheduler = entMan.System<WGEncounterSchedulerSystem>();
        var encounters = entMan.System<WGEncounterSystem>();

        await server.WaitAssertion(() =>
        {
            SetPrivate(entMan.System<GameTicker>(), nameof(GameTicker.DefaultMap), map.MapId);
            foreach (var (x, name) in new[] { (0f, "WG test a"), (9000f, "WG test b"), (18000f, "WG test c") })
            {
                var (grid, _) = Station(entMan, map, new Vector2(x, 0f), name);
                entMan.EnsureComponent<DockingComponent>(entMan.SpawnAttachedTo(null, new EntityCoordinates(grid, 0.5f, 0.5f)));
            }

            var budget = encounters.ActiveCost();
            var count = encounters.ActiveCount();
            Assert.That(scheduler.TryScheduleFreight(out var run), Is.True, "A freight run should start on its own schedule.");
            var comp = entMan.GetComponent<WGEncounterComponent>(run);
            Assert.That(comp.Freight, Is.True);
            Assert.That(comp.Stops.Count, Is.GreaterThanOrEqualTo(2), "A freight run should call at stations.");
            Assert.That(encounters.ActiveFreight(), Is.EqualTo(1));
            Assert.That(encounters.ActiveCount(), Is.EqualTo(count), "A freight run shouldn't take a storyteller slot.");
            Assert.That(encounters.ActiveCost(), Is.EqualTo(budget), "A freight run shouldn't take storyteller budget.");

            for (var i = 0; i < 6; i++)
            {
                scheduler.TryScheduleFreight(out _);
            }

            var cap = server.CfgMan.GetCVar(Content.Shared._WG.CCVar.EncountersCVars.FreightMaxActive);
            Assert.That(encounters.ActiveFreight(), Is.LessThanOrEqualTo(cap), "Freight should keep to its own cap.");

            foreach (var uid in entMan.EntityQuery<WGEncounterComponent>().Select(running => running.Owner).ToList())
            {
                encounters.End(uid);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RaidersOnTheApproachesBlockadeAStation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();
        var sector = entMan.System<WGTradeSectorSystem>();
        var encounters = entMan.System<WGEncounterSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var chute = TradeTestWorld.MarketChute(entMan, map);
            entMan.EnsureComponent<DockingComponent>(entMan.SpawnAttachedTo(null, map.GridCoords));
            var profile = market.Profile(grid);
            var calm = market.Quote(chute, Medicine)!.Value.Amount;

            var run = entMan.Spawn();
            var comp = entMan.AddComponent<WGEncounterComponent>(run);
            comp.Prototype = "WGEncounterStationBlockade";
            comp.Blockades = true;
            comp.Stops.Add(grid);
            Assert.That(sector.IsBlockaded(grid), Is.False, "An encounter that hasn't begun blockades nothing.");

            comp.Begun = true;
            Assert.That(sector.IsBlockaded(grid), Is.True);
            Assert.That(sector.Blockaded(), Does.Contain(grid), "The Market app should list the blockade.");
            var scheduler = entMan.System<WGEncounterSchedulerSystem>();
            Assert.That(scheduler.Stations(map.MapId).Select(station => station.Owner), Does.Not.Contain(grid),
                "Freighters should stay away from a blockaded station.");
            Assert.That(entMan.System<WGSectorTerritorySystem>().Stations(map.MapId).Select(station => station.Owner), Does.Contain(grid),
                "Sector control's own station list should keep a blockaded station.");
            var quote = market.Quote(chute, Medicine)!.Value;
            Assert.That(quote.Amount, Is.EqualTo((int) (calm * profile.BlockadeFactor)).Within(1), "A blockaded station should pay relief prices.");
            Assert.That(quote.Reason, Is.EqualTo((LocId) "wg-trade-reason-blockade"));

            encounters.Resolve(run, WGEncounterResolution.Destroyed);
            Assert.That(sector.IsBlockaded(grid), Is.False, "Destroying the raiders should lift the blockade.");
            entMan.DeleteEntity(run);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A named station grid with a cargo market, and its station.</summary>
    private static (EntityUid Grid, EntityUid Station) Station(IEntityManager entMan, TestMapData map, Vector2 position, string name)
    {
        var grid = TradeTestWorld.Grid(entMan, map, position, name);
        var station = entMan.Spawn();
        entMan.EnsureComponent<StationDataComponent>(station);
        entMan.System<StationSystem>().AddGridToStation(station, grid);
        entMan.EnsureComponent<CargoMarketDataComponent>(station);
        return (grid, station);
    }

    private static void SetPrivate(GameTicker ticker, string property, object value)
    {
        typeof(GameTicker).GetProperty(property, BindingFlags.Public | BindingFlags.Instance)!.GetSetMethod(true)!.Invoke(ticker, new[] { value });
    }
}
