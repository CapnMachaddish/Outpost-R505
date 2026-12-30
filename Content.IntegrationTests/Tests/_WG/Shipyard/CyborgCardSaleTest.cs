#nullable enable
using System.Linq;
using Content.Server._NF.SectorServices;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Shuttles.Components;
using Content.Server.Silicons.Borgs;
using Content.Server.Station.Systems;
using Content.Server.StationRecords;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.ShiftEnd;
using Content.Shared._WG.Traders;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>What a ship sale leaves at the shipyard of the ID cards aboard.</summary>
[TestFixture]
[TestOf(typeof(ShipyardSystem))]
public sealed class CyborgCardSaleTest
{
    private const string Cyborg = "WGBorgAiShip";
    private const string Vessel = "Guppy";

    /// <summary>
    /// The cards of cyborgs sold with a ship go with them, at a console and at the used ship salesman. A loose card aboard and
    /// a cyborg's card that holds a deed are put down at the shipyard.
    /// </summary>
    [Test]
    [TestCase("ComputerShipyard", false)]
    [TestCase("WGTraderUsedShips", true)]
    public async Task CyborgCardsAreSoldWithTheShip(string buyer, bool trader)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var shipyard = entMan.System<ShipyardSystem>();
        var deck = map.Grid.Owner;
        EntityUid station = default, console = default, ship = default;
        EntityUid issued = default, held = default, deeded = default, loose = default;

        await server.WaitAssertion(() =>
        {
            station = entMan.Spawn();
            entMan.EnsureComponent<StationDataComponent>(station);
            entMan.EnsureComponent<StationRecordsComponent>(station);
            entMan.EnsureComponent<StationSectorServiceHostComponent>(station);
            entMan.System<StationSystem>().AddGridToStation(station, deck);

            console = entMan.SpawnAttachedTo(buyer, new EntityCoordinates(deck, 0.5f, 0.5f));
            if (trader)
                Assert.That(shipyard.TryHostConsole(console, entMan.GetComponent<TraderUsedShipsComponent>(console).Console, out _), Is.True);
            // The shift-end shipyard's mark: it buys a ship that isn't docked.
            entMan.EnsureComponent<WGShiftEndShipyardComponent>(console);

            shipyard.SetupShipyardIfNeeded();
            var path = server.ProtoMan.Index<VesselPrototype>(Vessel).ShuttlePath;
            Assert.That(entMan.System<MapLoaderSystem>().TryLoadGrid(map.MapId, path, out var grid, offset: new System.Numerics.Vector2(100f, 0f)), Is.True);
            ship = grid!.Value.Owner;
            var aboard = Aboard(entMan, ship);

            // One that never picked a type, with its card in the chassis.
            issued = Card(entMan, entMan.SpawnAttachedTo(Cyborg, aboard));
            // One with its card out in its gripper hand.
            var active = entMan.SpawnAttachedTo(Cyborg, aboard);
            PickType(server, active);
            TakeOutGripper(entMan, active);
            held = Card(entMan, active);
            // One whose card holds a deed.
            deeded = Card(entMan, entMan.SpawnAttachedTo(Cyborg, aboard));
            entMan.AddComponent<ShuttleDeedComponent>(deeded);

            loose = entMan.SpawnAttachedTo("PassengerIDCard", aboard);
            entMan.EnsureComponent<IdCardOwnerComponent>(loose).UserId = pair.Player!.UserId;
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var result = shipyard.TrySellShuttle(station, ship, console, out _);
            Assert.That(result.Error, Is.EqualTo(ShipyardSystem.ShipyardSaleError.Success), $"The sale failed: {result.OrganicName}");

            Assert.That(entMan.EntityExists(issued), Is.False, "The card in a chassis was left behind.");
            Assert.That(entMan.EntityExists(held), Is.False, "The card in a gripper hand was left behind.");
            Assert.That(entMan.GetComponent<TransformComponent>(loose).ParentUid, Is.EqualTo(deck), "A loose card should be put down at the shipyard.");
            Assert.That(entMan.GetComponent<TransformComponent>(deeded).ParentUid, Is.EqualTo(deck), "A card with a deed should be put down at the shipyard.");

            var left = entMan.AllEntityQueryEnumerator<WGBorgIdCardComponent, TransformComponent>();
            while (left.MoveNext(out var uid, out _, out var xform))
                Assert.That(uid == deeded || xform.GridUid != deck, Is.True, "Another cyborg card lies at the shipyard.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A spot aboard: where the helm stands.</summary>
    private static EntityCoordinates Aboard(IEntityManager entMan, EntityUid ship)
    {
        var helms = entMan.AllEntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (helms.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == ship)
                return xform.Coordinates;
        }

        Assert.Fail("The ship has no helm.");
        return default;
    }

    private static EntityUid Card(IEntityManager entMan, EntityUid borg)
    {
        Assert.That(entMan.System<WGBorgIdCardSystem>().TryGetCard(borg, out var card), Is.True, "The cyborg has no card.");
        return card;
    }

    private static void PickType(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server, EntityUid borg)
    {
        var subtype = server.ProtoMan.EnumeratePrototypes<BorgSubtypePrototype>().First(proto => proto.ParentBorgType.Id == "engineering");
        server.EntMan.EventBus.RaiseLocalEvent(borg, new BorgSelectTypeMessage("engineering", subtype.ID)
        {
            Actor = borg,
            UiKey = BorgSwitchableTypeUiKey.SelectBorgType,
        });
    }

    private static void TakeOutGripper(IEntityManager entMan, EntityUid borg)
    {
        var borgs = entMan.System<BorgSystem>();
        borgs.InstallAllModules(borg);
        borgs.UnselectModule(borg);
        borgs.SelectModule(borg, entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities
            .Single(module => entMan.GetComponent<MetaDataComponent>(module).EntityPrototype?.ID == "WGBorgModuleGripper"));
    }
}
