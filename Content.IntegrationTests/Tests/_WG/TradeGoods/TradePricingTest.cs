#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Server._Mono.AlertLevel;
using Content.Server._NF.SectorServices;
using Content.Server._WG.CargoLoad;
using Content.Server._WG.SectorControl.Systems;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.GameTicking;
using Content.Shared._Crescent.Dispenser;
using Content.Shared._WG.SectorControl;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.TradeGoods;

/// <summary>
/// Live chute prices: recovery after a dump, one shelf per station, the printed price sheet, a pending quote's
/// safety, war demand, shortage expiry and a blockade broken by traffic.
/// </summary>
[TestFixture]
[TestOf(typeof(WGTradeMarketSystem))]
public sealed class TradePricingTest
{
    private const string ChuteProto = "CargoChuteTradeMall";
    private const string TsfChute = "CargoChuteTSFMC";
    private const string CrateProto = "TradeGoodFabric";
    private const string Ammo = "TradeGoodAmmo";
    private const string Medical = "TradeGoodMedicalSupplies";
    private const string Blockader = "WGTestTradeBlockader";

    [TestPrototypes]
    private const string Prototypes = @"
- type: wgSectorFaction
  id: WGTestTradeBlockader
  name: cmd-wg_sector-hint-faction
  color: Red
  blockades: true
";

    /// <summary>A one-tile grid at a map position, optionally named.</summary>
    private static EntityUid Grid(IEntityManager entMan, TestMapData map, Vector2 position, string? name = null)
    {
        var mapSys = entMan.System<SharedMapSystem>();
        var grid = mapSys.CreateGridEntity(map.MapId);
        mapSys.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
        entMan.System<SharedTransformSystem>().SetCoordinates(grid.Owner, new EntityCoordinates(map.MapUid, position));
        if (name != null)
            entMan.System<MetaDataSystem>().SetEntityName(grid.Owner, name);

        return grid.Owner;
    }

    /// <summary>An anchored chute on a grid's tile.</summary>
    private static EntityUid Chute(IEntityManager entMan, EntityUid grid, string proto = ChuteProto)
    {
        var chute = entMan.SpawnAttachedTo(proto, new EntityCoordinates(grid, 0.5f, 0.5f));
        if (!entMan.GetComponent<TransformComponent>(chute).Anchored)
            entMan.System<SharedTransformSystem>().AnchorEntity(chute);

        return chute;
    }

    /// <summary>A crate made on a grid, then carried somewhere.</summary>
    private static EntityUid Crate(IEntityManager entMan, EntityUid madeOn, EntityCoordinates to, string proto = CrateProto)
    {
        var crate = entMan.SpawnAttachedTo(proto, new EntityCoordinates(madeOn, 0.5f, 0.5f));
        entMan.System<SharedTransformSystem>().SetCoordinates(crate, to);
        return crate;
    }

    /// <summary>Papers of one prototype on a map.</summary>
    private static List<EntityUid> Papers(IEntityManager entMan, MapId map, string proto)
    {
        var papers = new List<EntityUid>();
        var query = entMan.AllEntityQueryEnumerator<PaperComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var meta))
        {
            if (xform.MapID == map && meta.EntityPrototype?.ID == proto)
                papers.Add(uid);
        }

        return papers;
    }

    /// <summary>Puts the dummy ticker in a round, optionally on a map as the sector map, as the sector tests do.</summary>
    private static void StartRound(GameTicker ticker, MapId? sectorMap)
    {
        if (sectorMap is { } map)
            SetPrivate(ticker, nameof(GameTicker.DefaultMap), map);

        SetPrivate(ticker, nameof(GameTicker.RunLevel), GameRunLevel.InRound);
    }

    private static void SetPrivate(GameTicker ticker, string property, object value)
    {
        typeof(GameTicker).GetProperty(property, BindingFlags.Public | BindingFlags.Instance)!.GetSetMethod(true)!.Invoke(ticker, new[] { value });
    }

    [Test]
    public async Task DumpRecoversWithinTheRecoveryWindow()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();
        var economy = entMan.System<WGTradeEconomySystem>();

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
            var chute = entMan.SpawnAttachedTo(ChuteProto, map.GridCoords);
            var user = entMan.SpawnAttachedTo(null, map.GridCoords);
            var far = Grid(entMan, map, new Vector2(5000f, 0f));
            var grid = map.Grid.Owner;
            var profile = market.Profile(grid);
            var basePrice = market.Quote(chute, CrateProto)!.Value.Base;

            const int dump = 20;
            for (var i = 0; i < dump; i++)
            {
                market.Sell(chute, Crate(entMan, far, map.GridCoords), user);
            }

            var dumped = market.Quote(chute, CrateProto)!.Value;
            Assert.That(dumped.Amount, Is.LessThan(basePrice * 0.9f), "The dump should push the price well below base.");

            // A station outside the economy settles back on the half-life: log2(10) of them leaves a tenth of the glut.
            var hours = (float) (profile.HalfLife.TotalHours * System.Math.Log2(10));
            economy.Tick(hours);
            var row = market.Row(grid, CrateProto);
            row.Priced = row.Stock / profile.StockTarget;
            var recovered = market.Quote(chute, CrateProto)!.Value;
            Assert.That(recovered.Amount, Is.GreaterThanOrEqualTo(basePrice * 0.9f),
                $"Price {recovered.Amount} hadn't recovered to 0.9x of {basePrice} after {hours} hours.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChutesOnOneStationShareAShelf()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
            var first = entMan.SpawnAttachedTo(ChuteProto, map.GridCoords);
            var second = entMan.SpawnAttachedTo(ChuteProto, map.GridCoords);
            var otherStation = Grid(entMan, map, new Vector2(10000f, 0f));
            var elsewhere = Chute(entMan, otherStation);
            var user = entMan.SpawnAttachedTo(null, map.GridCoords);
            var far = Grid(entMan, map, new Vector2(5000f, 0f));

            var basePrice = market.Quote(second, CrateProto)!.Value.Amount;
            for (var i = 0; i < 5; i++)
            {
                market.Sell(first, Crate(entMan, far, map.GridCoords), user);
            }

            var atFirst = market.Quote(first, CrateProto)!.Value;
            var atSecond = market.Quote(second, CrateProto)!.Value;
            Assert.That(atSecond.Amount, Is.LessThan(basePrice), "Sales at one chute should lower the other chute on the same station.");
            Assert.That(atSecond.Amount, Is.EqualTo(atFirst.Amount), "Two chutes on one station should quote alike.");
            Assert.That(market.Quote(elsewhere, CrateProto)!.Value.Amount, Is.EqualTo(market.Quote(elsewhere, CrateProto)!.Value.Base),
                "Sales on one station shouldn't move another station's price.");

            // And the other way round: selling at the other station leaves this one where it was.
            market.Sell(elsewhere, Crate(entMan, far, new EntityCoordinates(otherStation, 0.5f, 0.5f)), user);
            Assert.That(market.Quote(first, CrateProto)!.Value.Amount, Is.EqualTo(atFirst.Amount));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A station paying more for a crate than its own vendors charge pays out on every crate swapped with another station,
    /// with neither shelf moving. Every chute beside every trade vendor, at any shelf level, listed or restocking, and
    /// again under a rush order, which raises what chutes pay and not what vendors charge: the chute pays less than the
    /// vendor charges and less than its base price, or the station is short and its vendors keep the crate.
    /// </summary>
    [Test]
    public async Task ChutesNeverPayMoreThanTheirVendorsCharge()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
            entMan.System<WGTradeShortageSystem>().Clear();
            var rushes = entMan.System<WGTradeRushSystem>();
            rushes.Clear();
            var grid = map.Grid.Owner;
            var profile = market.Profile(grid);
            var factory = entMan.ComponentFactory;

            var chutes = new List<EntityUid>();
            var vendors = new List<EntityUid>();
            foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract)
                    continue;

                if (proto.TryComp<DispenserComponent>(out var dispenser, factory) && dispenser.Inventory.Count > 0)
                    chutes.Add(Chute(entMan, grid, proto.ID));
                else if (proto.TryComp<WGTradeVendorComponent>(out _, factory))
                    vendors.Add(entMan.SpawnAttachedTo(proto.ID, map.GridCoords));
            }

            Assert.That(chutes, Is.Not.Empty);
            Assert.That(vendors, Is.Not.Empty);

            var scarce = (int) (profile.StockTarget * profile.ScarceLevel);
            var levels = new[] { 0, 1, scarce - 1, scarce, (int) profile.StockTarget / 2, (int) profile.StockTarget, profile.VendorStock };
            var listed = 0;
            var restocked = 0;
            var rushed = 0;
            void Check()
            {
                foreach (var good in market.StockedGoods(grid))
                {
                    foreach (var stock in levels)
                    {
                        market.SetVendorStock(grid, good, stock + 1);
                        var kept = market.ForSale(grid, good) == 0;
                        market.SetVendorStock(grid, good, stock);
                        var charged = vendors.Min(vendor => market.BuyQuote(vendor, good)!.Value.Amount);
                        var cheapest = vendors.Min(vendor => market.BuyQuote(vendor, good)!.Value.Base);
                        foreach (var chute in chutes)
                        {
                            if (market.Quote(chute, good) is not { } quote)
                                continue;

                            if (quote.Reason == (LocId) "wg-trade-reason-rush")
                                rushed++;
                            else if (entMan.GetComponent<DispenserComponent>(chute).Inventory.ContainsKey(good))
                                listed++;
                            else
                                restocked++;

                            if (kept)
                                continue;

                            Assert.That(quote.Amount, Is.LessThan(charged),
                                $"{entMan.ToPrettyString(chute)} pays {quote.Amount} ({quote.Reason}) for {good} at a shelf of {stock}, and the vendor beside it sells one for {charged}.");

                            // A vendor's price trails its stock, so the crate may have been bought before the price rose.
                            Assert.That(quote.Amount, Is.LessThan(cheapest),
                                $"{entMan.ToPrettyString(chute)} pays {quote.Amount} ({quote.Reason}) for {good} at a shelf of {stock}, and the vendor beside it sold one for {cheapest} before its price caught up.");
                        }
                    }
                }
            }

            Check();
            Assert.That(listed, Is.GreaterThan(0), "No chute lists a good a trade vendor sells, so the listed price isn't tested.");
            Assert.That(restocked, Is.GreaterThan(0), "No chute took a good to restock, so the restock price isn't tested.");

            var rush = rushes.Start(new ProtoId<WGTradeRushPrototype>("WGTradeRushIndustrial"));
            Assert.That(rush?.Grid, Is.EqualTo(grid), "No rush opened at the test's station.");
            Check();
            rushes.Clear();
            Assert.That(rushed, Is.GreaterThan(0), "No chute quoted a rush price, so a raise only chutes get isn't tested.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PaperPrintsLivePrices()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();
        var cargo = entMan.System<WGCargoLoadSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();

        EntityUid chute = default, user = default;
        var printed = 0;
        string header = string.Empty;

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
            chute = entMan.SpawnAttachedTo(ChuteProto, map.GridCoords);
            user = entMan.SpawnAttachedTo(null, map.GridCoords);
            var dispenser = entMan.GetComponent<DispenserComponent>(chute);

            // One good off its base, so the sheet has to be live rather than the static manifest. (Sell would leave a
            // pending quote, which the payout pays instead of printing.)
            market.SetVendorStock(map.Grid.Owner, CrateProto, 140);
            Assert.That(market.Quote(chute, CrateProto)!.Value.Amount, Is.LessThan(market.Quote(chute, CrateProto)!.Value.Base));
            Assert.That(dispenser.Inventory.Keys.Any(good => cargo.GoodWeight(good) > 0f), Is.True,
                "No listed good has a weight, so the per-tonne figure isn't tested.");

            var before = Papers(entMan, map.MapId, dispenser.DefaultItem);
            Assert.That(market.Payout(chute, dispenser, dispenser.DefaultItem), Is.True, "The empty-hand paper should be handled.");
            var papers = Papers(entMan, map.MapId, dispenser.DefaultItem).Except(before).ToList();
            Assert.That(papers, Has.Count.EqualTo(1), "The empty-hand payout should print exactly one paper.");
            var content = entMan.GetComponent<PaperComponent>(papers[0]).Content;

            header = loc.GetString("wg-trade-paper-header", ("station", market.StationName(chute)));
            Assert.That(content, Does.Contain(header));
            foreach (var good in dispenser.Inventory.Keys)
            {
                var quote = market.Quote(chute, good)!.Value;
                var tonnes = cargo.GoodWeight(good);
                var line = loc.GetString("wg-trade-price-line",
                    ("good", market.GoodName(good)),
                    ("amount", quote.Amount),
                    ("trend", WGTradeMarketSystem.Trend(quote.Factor)),
                    ("reason", loc.GetString(quote.Reason)),
                    ("tonnes", tonnes),
                    ("perTonne", tonnes > 0f ? (int) (quote.Amount / tonnes) : 0));
                Assert.That(content, Does.Contain(line), $"The paper doesn't show {good} at its live price.");
            }

            // A real empty-hand press goes through the chute's dispense delay to the same sheet.
            printed = Papers(entMan, map.MapId, dispenser.DefaultItem).Count;
            var press = new ActivateInWorldEvent(user, chute, true);
            entMan.EventBus.RaiseLocalEvent(chute, press);
            Assert.That(press.Handled, Is.True, "An idle chute should answer an empty-hand press.");
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            var dispenser = entMan.GetComponent<DispenserComponent>(chute);
            var papers = Papers(entMan, map.MapId, dispenser.DefaultItem);
            Assert.That(papers, Has.Count.EqualTo(printed + 1), "The empty-hand press didn't print a paper.");
            Assert.That(papers.Any(paper => entMan.GetComponent<PaperComponent>(paper).Content.Contains(header)), Is.True);
            Assert.That(TradeTestHelpers.CashOnMap(entMan, map.MapId), Is.Zero, "An empty-hand press paid out cash.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PendingQuoteIsNeitherPrintedOverNorPaidTwice()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();
        var interaction = entMan.System<SharedInteractionSystem>();

        EntityUid chute = default, user = default, far = default, second = default;
        string paperProto = string.Empty;
        var quoted = 0;

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
            chute = entMan.SpawnAttachedTo(ChuteProto, map.GridCoords);
            user = entMan.SpawnAttachedTo(null, map.GridCoords);
            far = Grid(entMan, map, new Vector2(5000f, 0f));
            var dispenser = entMan.GetComponent<DispenserComponent>(chute);
            paperProto = dispenser.DefaultItem;

            var crate = Crate(entMan, far, map.GridCoords);
            quoted = market.Quote(chute, CrateProto)!.Value.Amount;
            Assert.That(interaction.InteractUsing(user, crate, chute, map.GridCoords, false, false), Is.True);
            Assert.That(dispenser.Dispensing, Is.True);
            Assert.That(entMan.GetComponent<WGTradeChuteComponent>(chute).PendingAmount, Is.EqualTo(quoted));

            // An empty-hand press while the sale is in the chute is ignored: no paper, and the quote stays put.
            var press = new ActivateInWorldEvent(user, chute, true);
            entMan.EventBus.RaiseLocalEvent(chute, press);
            Assert.That(press.Handled, Is.False, "A busy chute shouldn't take an empty-hand press.");
            Assert.That(dispenser.DispensingItemId, Is.Not.EqualTo(paperProto), "The press replaced the sale being dispensed.");
            Assert.That(entMan.GetComponent<WGTradeChuteComponent>(chute).PendingAmount, Is.EqualTo(quoted));
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(TradeTestHelpers.CashOnMap(entMan, map.MapId), Is.EqualTo(quoted), "The sale wasn't paid exactly once.");
            Assert.That(Papers(entMan, map.MapId, paperProto), Is.Empty, "A paper was printed during a sale.");
            Assert.That(entMan.GetComponent<WGTradeChuteComponent>(chute).PendingAmount, Is.Null);

            // A chute that goes while a sale is pending pays nothing.
            second = Crate(entMan, far, map.GridCoords);
            Assert.That(interaction.InteractUsing(user, second, chute, map.GridCoords, false, false), Is.True);
            Assert.That(entMan.GetComponent<WGTradeChuteComponent>(chute).PendingAmount, Is.Not.Null);
            entMan.DeleteEntity(chute);
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(second), Is.True);
            Assert.That(TradeTestHelpers.CashOnMap(entMan, map.MapId), Is.EqualTo(quoted), "A deleted chute paid its pending quote.");
            Assert.That(Papers(entMan, map.MapId, paperProto), Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WarDemandRaisesOnlyNavyChutes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();
        var war = entMan.System<WarLevelSystem>();

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
            var navy = entMan.SpawnAttachedTo(TsfChute, map.GridCoords);
            var civil = Chute(entMan, Grid(entMan, map, new Vector2(10000f, 0f)));
            var profile = market.Profile(map.Grid.Owner);
            Assert.That(profile.WarDemandChutes.Contains(TsfChute), Is.True, $"{TsfChute} no longer pays war demand.");
            Assert.That(profile.WarDemandChutes.Contains(ChuteProto), Is.False, $"{ChuteProto} pays war demand; pick another civil chute.");

            // The war level lives on the sector service; a test map hosts one if the server has none.
            if (!entMan.EntityExists(entMan.System<SectorServiceSystem>().GetServiceEntity()))
                entMan.AddComponent<StationSectorServiceHostComponent>(map.MapUid);
            entMan.EnsureComponent<WarLevelComponent>(entMan.System<SectorServiceSystem>().GetServiceEntity());

            var peace = market.Quote(navy, Ammo)!.Value;
            Assert.That(peace.Reason, Is.Not.EqualTo((LocId) "wg-trade-reason-war"));
            war.SetLevel(true);
            try
            {
                Assert.That(war.GetWarLevel(navy), Is.True, "The test needs the war level to go hot.");

                var hot = market.Quote(navy, Ammo)!.Value;
                Assert.That(hot.Reason, Is.EqualTo((LocId) "wg-trade-reason-war"));
                Assert.That(hot.Amount, Is.EqualTo(peace.Amount * profile.WarFactor).Within(1));

                var civilQuote = market.Quote(civil, Ammo)!.Value;
                Assert.That(civilQuote.Reason, Is.Not.EqualTo((LocId) "wg-trade-reason-war"));
                Assert.That(civilQuote.Amount, Is.EqualTo(civilQuote.Base), "A civil chute shouldn't pay war demand.");
            }
            finally
            {
                // The pooled server is shared; leave the war cold for the next test.
                war.SetLevel(false);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShortageEndsAndPriceReturnsToBase()
    {
        // Dirty: the test puts the ticker in a round, so the pair needs a round restart before reuse.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();
        var shortages = entMan.System<WGTradeShortageSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        EntityUid chute = default;
        var basePrice = 0;
        var ticks = 0;

        await server.WaitAssertion(() =>
        {
            // Shortages only expire while a round runs.
            StartRound(entMan.System<GameTicker>(), null);
            entMan.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
            chute = entMan.SpawnAttachedTo(ChuteProto, map.GridCoords);
            basePrice = market.Quote(chute, CrateProto)!.Value.Amount;

            shortages.StartLocal(map.Grid.Owner, new HashSet<string> { CrateProto }, 2f, System.TimeSpan.FromSeconds(1), "wg-trade-goods-textiles");
            var raised = market.Quote(chute, CrateProto)!.Value;
            Assert.That(raised.Reason, Is.EqualTo((LocId) "wg-trade-reason-short"));
            Assert.That(raised.Amount, Is.EqualTo(basePrice * 2));
            ticks = timing.TickRate * 3;
        });

        await pair.RunTicksSync(ticks);

        await server.WaitAssertion(() =>
        {
            Assert.That(shortages.Active.Any(shortage => shortage.Grid == map.Grid.Owner), Is.False, "The shortage outlived its end.");
            var after = market.Quote(chute, CrateProto)!.Value;
            Assert.That(after.Amount, Is.EqualTo(basePrice), "The price should return to base when the shortage ends.");
            Assert.That(after.Reason, Is.EqualTo((LocId) "wg-trade-reason-steady"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TrafficBreaksABlockadeOnlyWhenTheLaneIsBusy()
    {
        // Dirty: the test makes its map the sector map in a round, so the pair needs a round restart before reuse.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();
        var sector = entMan.System<WGTradeSectorSystem>();
        var territory = entMan.System<WGSectorTerritorySystem>();
        var activity = entMan.System<WGSectorActivitySystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        var busy = new WGSectorCell(4, -2);
        var quiet = new WGSectorCell(-4, 2);
        EntityUid busyShip = default, quietShip = default, quietStation = default, quietChute = default;
        var ticks = 0;

        await server.WaitAssertion(() =>
        {
            // The blockade runs on the sector map: make the test map it, in a round.
            StartRound(entMan.System<GameTicker>(), map.MapId);
            Assert.That(territory.Enabled, Is.True, "Sector control is off.");
            Assert.That(territory.SectorMap, Is.EqualTo(map.MapId));

            var busyCentre = WGSectorHex.Centre(busy, territory.CellSize);
            var busyStation = Grid(entMan, map, busyCentre, "WG Trade Test Busy");
            quietStation = Grid(entMan, map, WGSectorHex.Centre(quiet, territory.CellSize), "WG Trade Test Quiet");
            var busyChute = Chute(entMan, busyStation);
            quietChute = Chute(entMan, quietStation);
            busyShip = Grid(entMan, map, busyCentre + new Vector2(200f, 0f), "WG Trade Test Runner");
            quietShip = Grid(entMan, map, WGSectorHex.Centre(quiet, territory.CellSize) + new Vector2(200f, 0f), "WG Trade Test Idler");
            var maker = Grid(entMan, map, busyCentre + new Vector2(5000f, 0f));
            var user = entMan.SpawnAttachedTo(null, map.GridCoords);

            var deadline = timing.CurTime + System.TimeSpan.FromSeconds(2);
            Assert.That(territory.Contest(map.MapId, busy, Blockader, deadline), Is.True);
            Assert.That(territory.Contest(map.MapId, quiet, Blockader, deadline), Is.True);
            var stations = sector.Attempts().Select(attempt => attempt.Station).ToList();
            Assert.That(stations, Does.Contain(busyStation).And.Contain(quietStation), "The contests weren't seen as blockade attempts.");
            Assert.That(market.Quote(busyChute, CrateProto)!.Value.Reason, Is.EqualTo((LocId) "wg-trade-reason-relief"));
            var started = territory.ContestOf(map.MapId, busy)!.Started;

            // A real haul delivered at the busy station counts as traffic and names its ship.
            var hauled = Crate(entMan, maker, new EntityCoordinates(busyStation, 0.5f, 0.5f));
            entMan.GetComponent<WGTradeOriginComponent>(hauled).Carrier = busyShip;
            Assert.That(market.WasHauled(busyChute, hauled), Is.True);
            market.Sell(busyChute, hauled, user);
            Assert.That(activity.IsQuiet(map.MapId, busy, started), Is.False, "A hauled delivery should mark its cell as traffic.");

            // A crate made at the quiet station names a seller but isn't traffic.
            var local = entMan.SpawnAttachedTo(CrateProto, new EntityCoordinates(quietStation, 0.5f, 0.5f));
            entMan.GetComponent<WGTradeOriginComponent>(local).Carrier = quietShip;
            market.Sell(quietChute, local, user);
            Assert.That(activity.IsQuiet(map.MapId, quiet, started), Is.True, "An unhauled sale shouldn't count as traffic.");

            ticks = timing.TickRate * 5;
        });

        await pair.RunTicksSync(ticks);

        await server.WaitAssertion(() =>
        {
            Assert.That(territory.ContestOf(map.MapId, busy), Is.Null, "The busy contest wasn't decided.");
            Assert.That(territory.ContestOf(map.MapId, quiet), Is.Null, "The quiet contest wasn't decided.");

            Assert.That(territory.Owner(map.MapId, busy), Is.Null, "Traffic should keep the busy cell free.");

            Assert.That(territory.Owner(map.MapId, quiet)?.Id, Is.EqualTo(Blockader), "A quiet cell should fall to the blockade.");
            Assert.That(sector.Blockaded(), Does.Contain(quietStation));
            Assert.That(market.Quote(quietChute, Medical)!.Value.Reason, Is.EqualTo((LocId) "wg-trade-reason-blockade"));
        });

        await pair.CleanReturnAsync();
    }
}
