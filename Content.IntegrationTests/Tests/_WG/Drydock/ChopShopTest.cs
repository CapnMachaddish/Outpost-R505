using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._NF.Bank;
using Content.Server._NF.Shipyard.Components;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._NF.Station.Components;
using Content.Server._WG.Administration.Systems;
using Content.Server._WG.Drydock;
using Content.Server._WG.Encounters.Components;
using Content.Server.Station.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Station.Components;
using Content.Shared._Mono.Company;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._WG.Drydock;
using Content.Shared.Cargo.Components;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Robust.Server.Physics;
using Robust.Shared;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>Tests the Chop-Shop's consoles: sheets and cash for a break, no repairs, and what counts as lawful property.</summary>
[TestFixture]
public sealed class ChopShopTest
{
    private static readonly ProtoId<VesselPrototype> GuppyProto = "Guppy";

    private const int HullSize = 4;

    /// <summary>Builds a mobile crane yard worked by a chop-shop console, with a 4x4 steel-walled hull in its berth.</summary>
    private static (EntityUid Console, EntityUid Crane, EntityUid Ship) SetUpChopShop(TestPair pair, MapId map)
    {
        var em = pair.Server.EntMan;
        var yard = MobileDrydockTest.SpawnMobileYard(pair, map);
        var at = em.GetComponent<TransformComponent>(yard.Console).Coordinates;
        em.DeleteEntity(yard.Console);
        var console = em.SpawnAttachedTo("WGComputerChopShop", at);
        DrydockTest.LinkCrane(pair, console, yard.Crane);

        var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
        Assert.That(pair.Server.System<WGDrydockSystem>().TryGetBerth(console, comp, out var berth), "The crane should make a berth.");

        var ship = DrydockTest.CreateShip(pair, map);
        DrydockTest.SetFloor(pair, ship, HullSize);
        DrydockTest.SpawnAnchored(pair, ship, "WallReinforced", new Vector2i(0, 0));
        DrydockTest.SpawnAnchored(pair, ship, "Autolathe", new Vector2i(2, 2));
        DrydockTest.PlaceOver(pair, ship, yard.Grid, berth.Area.Center);
        return (console, yard.Crane, ship);
    }

    /// <summary>Counts the thalers lying on a grid.</summary>
    private static int ThalersOn(TestPair pair, EntityUid grid, out int stacks)
    {
        var em = pair.Server.EntMan;
        var total = 0;
        stacks = 0;
        var query = em.EntityQueryEnumerator<CashComponent, StackComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var stack, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            total += stack.Count;
            stacks++;
        }

        return total;
    }

    /// <summary>
    /// A break at a chop shop stores nothing in its crane and pays 80% of the ship's shipyard price in thalers, printed
    /// by the console as the tiles come off, onto one stack, to the thaler its preview quoted. It sells no repairs.
    /// </summary>
    [Test]
    public async Task BreakPrintsShareOfShipValue()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        EntityUid console = default, crane = default, ship = default, actor = default, yard = default;
        var expected = 0;
        await server.WaitAssertion(() =>
        {
            (console, crane, ship) = SetUpChopShop(pair, map.MapId);
            yard = em.GetComponent<TransformComponent>(console).GridUid!.Value;
            em.AddComponent<VesselComponent>(ship).VesselId = "Guppy";
            expected = (int) (server.ProtoMan.Index<VesselPrototype>(GuppyProto).Price * 0.8);
            actor = em.Spawn("MobHuman", new MapCoordinates(0, 0, map.MapId));
        });

        await MobileDrydockTest.WaitForCranePower(pair, crane);

        await server.WaitAssertion(() =>
        {
            drydock.UpdateUi(console, force: true);
            Assert.That(server.System<SharedUserInterfaceSystem>().TryGetUiState<WGDrydockConsoleState>(console,
                WGDrydockConsoleUiKey.Key, out var state), Is.True, "The console should have a state.");
            Assert.Multiple(() =>
            {
                Assert.That(state!.BreakOnly, Is.True, "A chop shop should say it only breaks.");
                Assert.That(state.PaysWithMaterials, Is.False, "A chop shop should list no supplies.");
                Assert.That(state.Upgrades, Is.Empty, "A chop shop should offer no refits.");
                Assert.That(state.BreakCash, Is.EqualTo(expected), "The preview should quote 80% of the shipyard price.");
                Assert.That(state.BreakWarrant, Is.False, "An unregistered hull is anyone's.");
                Assert.That(state.ShipOwner, Is.EqualTo(Loc.GetString("drydock-ui-owner-none")), "An unregistered hull is nobody's.");
                Assert.That(state.MinutesEmpty, Is.Null, "No player has been aboard.");
            });

            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            Assert.That(drydock.TryStartRepair(console, comp, ship, actor), Is.False, "A chop shop should refuse a repair.");
            Assert.That(drydock.TryStartBreak(console, comp, ship, actor), Is.True, "The break should start.");
        });

        await DrydockTest.RunUntil(pair, 400, 5, () =>
            !em.TryGetComponent(console, out WGDrydockJobComponent job) || job.Done >= HullSize * HullSize / 2);

        await server.WaitAssertion(() =>
        {
            var midway = ThalersOn(pair, yard, out _);
            Assert.That(midway, Is.InRange(1, expected - 1), "Thalers should be printed as the tiles come off.");
        });

        await DrydockTest.RunUntil(pair, 400, 30, () => !em.HasComponent<WGDrydockJobComponent>(console));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.False, "The break should end.");
            var printed = ThalersOn(pair, yard, out var stacks);
            Assert.Multiple(() =>
            {
                Assert.That(em.Deleted(ship), Is.True, "The hull should be gone.");
                Assert.That(server.System<SharedMaterialStorageSystem>().GetMaterialAmount(crane, "Steel", localOnly: true), Is.Zero,
                    "A chop shop should store nothing in its crane.");
                Assert.That(printed, Is.EqualTo(expected), "The whole hull should print 80% of the shipyard price.");
                Assert.That(stacks, Is.EqualTo(1), "The bills should pile on one stack while nobody takes it.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A break that is stopped part way and started again pays only what is left: the hull as a whole never prints more
    /// than 80% of its shipyard price.
    /// </summary>
    [Test]
    public async Task RestartedBreakPaysOnlyTheRest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var xforms = server.System<SharedTransformSystem>();

        EntityUid console = default, crane = default, ship = default, actor = default, yard = default;
        var expected = 0;
        var berthed = Vector2.Zero;
        await server.WaitAssertion(() =>
        {
            (console, crane, ship) = SetUpChopShop(pair, map.MapId);
            yard = em.GetComponent<TransformComponent>(console).GridUid!.Value;
            em.AddComponent<VesselComponent>(ship).VesselId = "Guppy";
            expected = (int) (server.ProtoMan.Index<VesselPrototype>(GuppyProto).Price * 0.8);
            actor = em.Spawn("MobHuman", new MapCoordinates(0, 0, map.MapId));
            berthed = xforms.GetWorldPosition(ship);
        });

        await MobileDrydockTest.WaitForCranePower(pair, crane);
        await server.WaitAssertion(() =>
            Assert.That(drydock.TryStartBreak(console, em.GetComponent<WGDrydockConsoleComponent>(console), ship, actor), Is.True));

        await DrydockTest.RunUntil(pair, 400, 5, () =>
            !em.TryGetComponent(console, out WGDrydockJobComponent job) || job.Done >= HullSize * HullSize / 2);

        // Taking the hull out of the berth stops the break.
        var paidFirst = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(ship), Is.False, "Half the hull should still stand.");
            paidFirst = ThalersOn(pair, yard, out _);
            Assert.That(paidFirst, Is.InRange(1, expected - 1), "The first break should have paid part of the hull.");
            xforms.SetWorldPosition(ship, berthed + new Vector2(500f, 0f));
        });
        await DrydockTest.RunUntil(pair, 100, 10, () => !em.HasComponent<WGDrydockJobComponent>(console));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.False, "Leaving the berth should stop the break.");
            xforms.SetWorldPosition(ship, berthed);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            drydock.UpdateUi(console, force: true);
            Assert.That(server.System<SharedUserInterfaceSystem>().TryGetUiState<WGDrydockConsoleState>(console,
                WGDrydockConsoleUiKey.Key, out var state), Is.True);
            Assert.That(state!.BreakCash, Is.EqualTo(expected - ThalersOn(pair, yard, out _)), "The preview should quote only what is left.");
            Assert.That(drydock.TryStartBreak(console, comp, ship, actor), Is.True, "The rest of the hull should break.");
        });

        await DrydockTest.RunUntil(pair, 400, 30, () => !em.HasComponent<WGDrydockJobComponent>(console));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(ship), Is.True, "The hull should be gone.");
            Assert.That(ThalersOn(pair, yard, out _), Is.EqualTo(expected), "Both breaks together should print 80% of the shipyard price.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A deed in someone else's name and a live lawful encounter ship are lawful property; the breaker's own deed, an
    /// outlaw's encounter ship and a derelict are not.
    /// </summary>
    [Test]
    public async Task LawfulPropertyRules()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var console = em.Spawn("WGComputerChopShop", new MapCoordinates(0, 0, map.MapId));
            var chop = em.GetComponent<WGDrydockChopShopComponent>(console);
            var breaker = em.Spawn("MobHuman", new MapCoordinates(0, 0, map.MapId));
            server.System<MetaDataSystem>().SetEntityName(breaker, "Jo Breaker");

            var deeded = DrydockTest.CreateShip(pair, map.MapId, new Vector2(100f, 0f));
            var deed = em.AddComponent<ShuttleDeedComponent>(deeded);
#pragma warning disable RA0002
            deed.ShuttleOwner = "Someone Else";
#pragma warning restore RA0002

            var pirate = EncounterShip(pair, map.MapId, "WGEncounterPirateRaiders", "raider", derelict: false);
            var navy = EncounterShip(pair, map.MapId, "WGEncounterTsfPatrol", "lead", derelict: false);
            var wreck = EncounterShip(pair, map.MapId, "WGEncounterTsfPatrol", "lead", derelict: true);

            Assert.Multiple(() =>
            {
                Assert.That(drydock.IsLawfulProperty(chop, deeded, breaker), Is.True, "Someone else's ship is lawful property.");
                Assert.That(drydock.IsLawfulProperty(chop, pirate, breaker), Is.False, "A pirate's ship is anyone's.");
                Assert.That(drydock.IsLawfulProperty(chop, navy, breaker), Is.True, "A navy ship is lawful property.");
                Assert.That(drydock.IsLawfulProperty(chop, wreck, breaker), Is.False, "A derelict is anyone's.");
            });

#pragma warning disable RA0002
            deed.ShuttleOwner = "Jo Breaker";
#pragma warning restore RA0002
            Assert.That(drydock.IsLawfulProperty(chop, deeded, breaker), Is.False, "The breaker's own ship is theirs to break.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A faction's ship can't be broken by its own faction, so a faction can't strip its own hulls for their materials,
    /// even under a player company's flag, but another faction or a factionless breaker can break it.
    /// </summary>
    [Test]
    public async Task OwnFactionCantBreakFactionHull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var ship = DrydockTest.CreateShip(pair, map.MapId, new Vector2(100f, 0f));
            var shipFaction = em.AddComponent<CompanyComponent>(ship);
            shipFaction.CompanyName = "TSF";

            EntityUid Breaker(string faction)
            {
                var mob = em.Spawn("MobHuman", new MapCoordinates(0, 0, map.MapId));
                em.EnsureComponent<CompanyComponent>(mob).CompanyName = faction;
                return mob;
            }

            var own = Breaker("TSF");
            var rival = Breaker("PDV");
            var none = Breaker("None");

            Assert.Multiple(() =>
            {
                Assert.That(drydock.FactionBreakRefusal(ship, own), Is.Not.Null, "Its own faction can't break a faction hull.");
                Assert.That(drydock.FactionBreakRefusal(ship, Breaker("TSFCivilian")), Is.Not.Null, "Its faction's civilian arm can't either.");
                Assert.That(drydock.FactionBreakRefusal(ship, Breaker("TSFHighComm")), Is.Not.Null, "Its faction's high command can't either.");
                Assert.That(drydock.FactionBreakRefusal(ship, rival), Is.Null, "Another faction can break a faction hull.");
                Assert.That(drydock.FactionBreakRefusal(ship, none), Is.Null, "A factionless breaker can break a faction hull.");
            });

            var factionless = DrydockTest.CreateShip(pair, map.MapId, new Vector2(-100f, 0f));
            em.AddComponent<CompanyComponent>(factionless).CompanyName = "None";
            Assert.That(drydock.FactionBreakRefusal(factionless, own), Is.Null, "A factionless hull is anyone's to break.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A ship bought with a voucher breaks for a share of the voucher's materials, one paid for breaks for a share of its
    /// price, and a piece cut off a voucher ship for nothing.
    /// </summary>
    [Test]
    public async Task VoucherShipsPayByTheirVoucher()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var protoMan = server.ProtoMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var chop = em.GetComponent<WGDrydockChopShopComponent>(em.Spawn("WGComputerChopShop", new MapCoordinates(0, 0, map.MapId)));
            var ship = DrydockTest.CreateShip(pair, map.MapId, new Vector2(100f, 0f));
            em.AddComponent<VesselComponent>(ship).VesselId = "Shiv";
            var deed = em.AddComponent<ShuttleDeedComponent>(ship);
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo((int) (protoMan.Index<VesselPrototype>("Shiv").Price * 0.8)), "A ship someone paid for breaks for its price.");

            var materials = protoMan.Index<LatheRecipePrototype>("ShipVoucherTsfT0Recipe").Materials
                .Sum(part => protoMan.Index(part.Key).Price * part.Value);
#pragma warning disable RA0002
            deed.PurchasedWithVoucher = true;
#pragma warning restore RA0002
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo((int) (materials * 0.4)).Within(1), "A voucher ship breaks for its voucher.");
            Assert.That(drydock.ChopPayout(chop, ship), Is.GreaterThan(0));

            // Two equal halves, once for a ship someone paid for and once for the voucher ship.
            EntityUid Split(EntityUid hull, Vector2 at)
            {
                var piece = DrydockTest.CreateShip(pair, map.MapId, at);
                DrydockTest.SetFloor(pair, hull, HullSize);
                DrydockTest.SetFloor(pair, piece, HullSize);
                var split = new GridSplitEvent(new[] { piece }, hull);
                em.EventBus.RaiseLocalEvent(hull, ref split, true);
                return piece;
            }

            var paid = DrydockTest.CreateShip(pair, map.MapId, new Vector2(200f, 0f));
            em.AddComponent<VesselComponent>(paid).VesselId = "Shiv";
            var paidHalf = Split(paid, new Vector2(300f, 0f));
            Assert.That(drydock.ChopPayout(chop, paidHalf), Is.EqualTo(protoMan.Index<VesselPrototype>("Shiv").Price * 0.4).Within(1), "Precondition: half a paid ship breaks for half its pay.");

            var half = Split(ship, new Vector2(-100f, 0f));
            Assert.That(drydock.ChopPayout(chop, half), Is.Zero, "A piece of a voucher ship paid.");
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo((int) (materials * 0.4)).Within(1), "The hull keeps the whole payout.");
            em.DeleteEntity(half);
            em.DeleteEntity(paidHalf);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A ship cut into pieces pays no more for all of them than it would have whole, by tiles, in any order. Tiles lost
    /// from the hull and pieces destroyed don't lower its pay.
    /// </summary>
    [Test]
    public async Task PiecesOfAShipShareOnePayout()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var maps = server.System<SharedMapSystem>();
        const int size = 12;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CVars.GridSplitting, true);
            var chop = em.GetComponent<WGDrydockChopShopComponent>(em.Spawn("WGComputerChopShop", new MapCoordinates(0, 0, map.MapId)));
            var ship = DrydockTest.CreateShip(pair, map.MapId, new Vector2(100f, 0f));
            var grid = em.GetComponent<MapGridComponent>(ship);
            DrydockTest.SetFloor(pair, ship, size);
            em.AddComponent<VesselComponent>(ship).VesselId = "Shiv";

            // A bought ship is its own station, which is what made each piece read as the whole ship.
            var station = em.Spawn();
            em.EnsureComponent<StationDataComponent>(station);
            em.EnsureComponent<ExtraShuttleInformationComponent>(station).Vessel = "Shiv";
            server.System<StationSystem>().AddGridToStation(station, ship);

            // Clears tiles from the hull and returns the piece that came off.
            EntityUid Cut(IEnumerable<Vector2i> cut)
            {
                var before = em.GetComponent<StationDataComponent>(station).Grids.ToHashSet();
                maps.SetTiles(ship, grid, cut.Select(index => (index, Tile.Empty)).ToList());
                return em.GetComponent<StationDataComponent>(station).Grids.Single(uid => !before.Contains(uid));
            }

            var whole = drydock.ChopPayout(chop, ship);
            Assert.That(whole, Is.GreaterThan(0));

            // Holes that split nothing off cost nothing.
            maps.SetTiles(ship, grid, new List<(Vector2i, Tile)> { (new Vector2i(3, 3), Tile.Empty), (new Vector2i(5, 3), Tile.Empty) });
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(whole), "Tiles lost in a fight lowered the pay.");

            // Cutting row 8 leaves 94 tiles on the hull and takes 34 off: rows 9 to 11, less two corners.
            maps.SetTiles(ship, grid, new List<(Vector2i, Tile)> { (new Vector2i(0, 11), Tile.Empty), (new Vector2i(11, 11), Tile.Empty) });
            var big = Cut(Enumerable.Range(0, size).Select(x => new Vector2i(x, 8)));
            var expected = whole * 34.0 / (34 + 94);
            Assert.That(drydock.ChopPayout(chop, big), Is.EqualTo(expected).Within(2), "A piece should pay by its tiles.");
            Assert.That(drydock.ChopPayout(chop, ship) + drydock.ChopPayout(chop, big), Is.InRange(whole - 2, whole), "The hull and its piece paid more than the ship.");

            // One tile, joined to the hull by one more.
            var floor = maps.GetTileRef(ship, grid, new Vector2i(0, 0)).Tile;
            maps.SetTiles(ship, grid, new List<(Vector2i, Tile)> { (new Vector2i(size, 0), floor), (new Vector2i(size + 1, 0), floor) });
            var hullBefore = drydock.ChopPayout(chop, ship);
            var tiny = Cut(new[] { new Vector2i(size, 0) });
            Assert.That(drydock.ChopPayout(chop, tiny), Is.LessThan(whole / 50), "A single tile paid like a ship.");
            Assert.That(drydock.ChopPayout(chop, ship) + drydock.ChopPayout(chop, big) + drydock.ChopPayout(chop, tiny), Is.InRange(whole - 3, whole));

            // A destroyed piece leaves its share to the hull; one a drydock has worked on keeps it, even past a repair.
            em.DeleteEntity(tiny);
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(hullBefore).Within(1));
            em.EnsureComponent<WGHulkComponent>(big);
            drydock.ReturnShares(ship);
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(hullBefore).Within(1), "The hull was paid for a piece already being broken up.");

            // A repaired hull is whole again, and what still floats beside it is worth nothing more.
            em.RemoveComponent<WGHulkComponent>(big);
            drydock.ReturnShares(ship);
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(whole).Within(1), "A repaired hull should pay in full.");
            Assert.That(drydock.ChopPayout(chop, big), Is.Zero);
            em.DeleteEntity(big);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A shipyard takes what a chop shop paid for parts of a ship off its price, and a chop shop goes by what a used lot
    /// charged for one.
    /// </summary>
    [Test]
    public async Task ShipsAreOnlyPaidForOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var shipyard = server.System<ShipyardSystem>();

        await server.WaitAssertion(() =>
        {
            var chop = em.GetComponent<WGDrydockChopShopComponent>(em.Spawn("WGComputerChopShop", new MapCoordinates(0, 0, map.MapId)));
            var console = em.Spawn("ComputerShipyard", new MapCoordinates(0, 0, map.MapId));
            var ship = DrydockTest.CreateShip(pair, map.MapId, new Vector2(100f, 0f));
            DrydockTest.SetFloor(pair, ship, HullSize);
            DrydockTest.SpawnAnchored(pair, ship, "Autolathe", new Vector2i(1, 1));
            em.AddComponent<VesselComponent>(ship).VesselId = "Shiv";

            var quote = shipyard.GetShipResaleValue(console, ship);
            Assert.That(quote, Is.GreaterThan(1), "Precondition: the hull sells for something.");
            var account = em.EnsureComponent<WGChopShareComponent>(ship);
            account.Paid = quote / 2;
            Assert.That(shipyard.GetShipResaleValue(console, ship), Is.EqualTo(quote - quote / 2), "Broken parts were paid for twice.");
            account.Paid = quote * 2;
            Assert.That(shipyard.GetShipResaleValue(console, ship), Is.Zero);

            account.LotPrice = 10000;
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(8000), "A used ship broke for more than it cost.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A hull two berths are breaking pays once: each prints only what the other hasn't.</summary>
    [Test]
    public async Task TwoBerthsShareOnePayout()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        EntityUid console = default, crane = default, ship = default, actor = default, yard = default;
        var expected = 0;
        await server.WaitAssertion(() =>
        {
            (console, crane, ship) = SetUpChopShop(pair, map.MapId);
            yard = em.GetComponent<TransformComponent>(console).GridUid!.Value;
            em.AddComponent<VesselComponent>(ship).VesselId = "Guppy";
            expected = (int) (server.ProtoMan.Index<VesselPrototype>(GuppyProto).Price * 0.8);
            actor = em.Spawn("MobHuman", new MapCoordinates(0, 0, map.MapId));
        });

        await MobileDrydockTest.WaitForCranePower(pair, crane);
        await server.WaitAssertion(() =>
        {
            Assert.That(drydock.TryStartBreak(console, em.GetComponent<WGDrydockConsoleComponent>(console), ship, actor), Is.True);
            // The other berth has printed half.
            em.GetComponent<WGHulkComponent>(ship).ChopPaid = expected / 2;
        });

        await DrydockTest.RunUntil(pair, 400, 30, () => !em.HasComponent<WGDrydockJobComponent>(console));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(ship), Is.True, "The hull should be gone.");
            Assert.That(ThalersOn(pair, yard, out _), Is.EqualTo(expected - expected / 2), "Two berths together paid for more than one ship.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>However many ships a printed voucher buys, breaking them all pays less than half of what it cost.</summary>
    [Test]
    public async Task NoVoucherPaysForItself()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.EntMan.ComponentFactory;
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var share = protoMan.Index<EntityPrototype>("WGComputerChopShop").TryComp<WGDrydockChopShopComponent>(out var chop, factory) ? chop.VoucherShare : 1f;
            var found = 0;
            Assert.Multiple(() =>
            {
                foreach (var recipe in protoMan.EnumeratePrototypes<LatheRecipePrototype>())
                {
                    if (recipe.Entities.Count > 0 || recipe.Result is not { } result || !protoMan.TryIndex(result, out var product)
                        || !product.TryComp<ShipyardVoucherComponent>(out var voucher, factory))
                        continue;

                    var cost = recipe.Materials.Sum(part => protoMan.Index(part.Key).Price * part.Value);
                    foreach (var ship in voucher.Vessels)
                    {
                        found++;
                        var paid = drydock.VoucherCost(ship) * share * Math.Max(voucher.RedemptionsLeft, 1u);
                        Assert.That(paid, Is.LessThan(cost * 0.5), $"{recipe.ID} pays for itself in {ship}s.");
                    }
                }
            });
            Assert.That(found, Is.GreaterThan(50));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Makes a grid one ship of a stand-in encounter of the given prototype.</summary>
    private static EntityUid EncounterShip(TestPair pair, MapId map, string prototype, string key, bool derelict)
    {
        var em = pair.Server.EntMan;
        var ship = DrydockTest.CreateShip(pair, map, new Vector2(-100f, 0f));
        var encounter = em.Spawn(null, new MapCoordinates(0, 0, map));
        var comp = em.AddComponent<WGEncounterComponent>(encounter);
        comp.Prototype = prototype;
        comp.Ships[key] = new WGEncounterShipState { Grid = ship, Derelict = derelict };
        var member = em.AddComponent<WGEncounterGridComponent>(ship);
        member.Encounter = encounter;
        member.Key = key;
        return ship;
    }

    /// <summary>
    /// A vessel spawned by an admin with no owner gets a station of its own but no deed; it is a ship, not an outpost,
    /// so it can be broken. Refused hulls say why on the console.
    /// </summary>
    [Test]
    public async Task OwnerlessSpawnedVesselIsBreakable()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var vessel = server.ProtoMan.Index<VesselPrototype>(GuppyProto);
            Assert.That(server.System<AdminVesselSpawnSystem>().TrySpawnVessel(vessel, map.MapId, new Vector2(800f, 0f), null,
                out var spawned, createStation: true), Is.True, "The Guppy should spawn.");
            var ship = spawned!.Value;
            Assert.That(em.HasComponent<StationMemberComponent>(ship), "The spawned vessel should be a station member.");

            var console = em.Spawn("WGComputerChopShop", new MapCoordinates(0, 0, map.MapId));
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            Assert.That(drydock.BreakRefusal(console, comp, ship), Is.Null, "An ownerless spawned vessel should be breakable.");

            var outpost = DrydockTest.CreateShip(pair, map.MapId, new Vector2(-800f, 0f));
            DrydockTest.SetFloor(pair, outpost, 2);
            em.AddComponent<StationMemberComponent>(outpost);
            Assert.That(drydock.BreakRefusal(console, comp, outpost), Is.Not.Null, "An outpost should still be refused.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Chop-Shop map loads with four chop-shop berths, each with its cranes, and a fence who books nothing.</summary>
    [Test]
    public async Task ChopShopMapLoads()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, new ResPath("/Maps/_WG/Drydock/chopshop.yml"),
                out var grid, offset: new Vector2(500f, 500f)), "chopshop.yml should load.");
            var station = grid!.Value.Owner;

            var consoles = 0;
            var query = em.EntityQueryEnumerator<WGDrydockConsoleComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var comp, out var xform))
            {
                if (xform.GridUid != station)
                    continue;

                consoles++;
                Assert.That(em.HasComponent<WGDrydockChopShopComponent>(uid), $"The {comp.Berth} console should be a chop shop.");
                Assert.That(drydock.TryGetBerth(uid, comp, out _), $"The {comp.Berth} berth should have cranes.");
            }

            Assert.Multiple(() =>
            {
                Assert.That(consoles, Is.EqualTo(4), "The Chop-Shop should have four berths.");
                Assert.That(DrydockTest.HailContactsOn(pair, station), Has.Count.EqualTo(1), "The fence should answer hails.");
                Assert.That(em.EntityQuery<WGDrydockOperatorComponent>().Any(), Is.False, "Nobody at the Chop-Shop books berths.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
