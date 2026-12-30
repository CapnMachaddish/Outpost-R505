#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.IntegrationTests.Tests._WG.ShipAccess;
using Content.Server._Mono.ShipRepair;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.IdReissue;
using Content.Server._WG.ShipAccess;
using Content.Server._WG.ShipAi;
using Content.Server._WG.Traders;
using Content.Server.Destructible;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.ShipAi;
using Content.Shared.Access.Systems;
using Content.Shared.Construction.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationRecords;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.ShipAi;

/// <summary>The deed card in a ship AI's core: who it makes the owner, when it drops, and that there is only one.</summary>
[TestFixture]
[TestOf(typeof(WGAiDeedServerSystem))]
public sealed class WGAiDeedTest
{
    /// <summary>
    /// A core that is destroyed, by damage or outright, leaves the card where it stood while its brain goes with it, and
    /// whoever picks the card up owns the ship and opens its doors.
    /// </summary>
    [TestCase("PlayerStationAiVessel", true)]
    [TestCase("WGShipAiCoreTSFMC", true)]
    [TestCase("PlayerStationAiVessel", false)]
    public async Task DestroyedCoreDropsTheDeed(string proto, bool damaged)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid ship = default, ai = default, core = default, card = default, door = default, stranger = default;

        await server.WaitAssertion(() =>
        {
            (ship, ai, core, card) = MakeAiShip(entMan, map, proto);
            // The door gets a tile of its own: in the core's it would push the card off the edge of the grid.
            var maps = entMan.System<SharedMapSystem>();
            maps.SetTile(ship, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            maps.SetTile(ship, map.Grid.Comp, new Vector2i(2, 0), map.Tile.Tile);
            door = entMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(ship, 2.5f, 0.5f));
            entMan.System<WGShipAccessServerSystem>().SetLocked((ship, entMan.GetComponent<WGShipAccessComponent>(ship)), true);
            var hands = entMan.System<SharedHandsSystem>();
            (stranger, _) = ShipAccessTest.SpawnPersonWithCard(entMan, hands, map, "Random Stranger", 9);
            Assert.That(Owns(entMan, ai, ship), Is.True, "The AI should own its ship through the card in its core.");
            Assert.That(entMan.System<AccessReaderSystem>().IsAllowed(stranger, door), Is.False, "Precondition: the ship is locked.");

            var unbolt = new UnanchorAttemptEvent(stranger, stranger);
            entMan.EventBus.RaiseLocalEvent(core, unbolt);
            Assert.That(unbolt.Cancelled, Is.False, "An empty core with a deed in it can't be unwrenched.");
            Assert.That(entMan.System<WGAiDeedServerSystem>().IsKept(ship), Is.True, "A records console would copy a deed kept in a core.");

            if (!damaged)
            {
                entMan.System<DestructibleSystem>().DestroyEntity(core);
                return;
            }

            // Far past any core's health, which its own test checks.
            var damage = new DamageSpecifier();
            damage.DamageDict["Blunt"] = FixedPoint2.New(10000);
            entMan.System<DamageableSystem>().TryChangeDamage(core, damage, ignoreResistances: true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(core) || entMan.EntityExists(ai), Is.False, "Precondition: the core is gone, and its brain with it.");
            Assert.That(entMan.EntityExists(card), Is.True, "The card went with the core.");
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(card), Is.False);
            Assert.That(entMan.GetComponent<TransformComponent>(card).GridUid, Is.EqualTo(ship), "The card should lie on the ship.");

            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(stranger, card), Is.True);
            Assert.That(Owns(entMan, stranger, ship), Is.True, "Whoever holds the card should own the ship.");
            Assert.That(entMan.System<AccessReaderSystem>().IsAllowed(stranger, door), Is.True, "The card should open the ship's doors.");
            Assert.That(CountCards(entMan), Is.EqualTo(1));
            Assert.That(entMan.System<WGAiDeedServerSystem>().IsKept(ship), Is.False, "A dropped card is a deed like any other.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A core deleted outright drops the card as well, but a ship that is deleted takes core and card with it.</summary>
    [Test]
    public async Task DeedOutlivesTheCoreButNotTheShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var kept = await pair.CreateTestMap();
        var lost = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var (home, _, core, card) = MakeAiShip(entMan, kept);
            entMan.DeleteEntity(core);
            Assert.That(entMan.EntityExists(card), Is.True, "A melted or deleted core should leave the card behind.");
            Assert.That(entMan.GetComponent<TransformComponent>(card).GridUid, Is.EqualTo(home), "The card should drop on the ship.");
            entMan.DeleteEntity(card);

            var (ship, _, _, gone) = MakeAiShip(entMan, lost);
            entMan.DeleteEntity(ship);
            Assert.That(entMan.EntityExists(gone), Is.False, "The deed of a ship that no longer exists was left behind.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An intellicard takes the AI and leaves the card, so the AI owns the ship only while it is in the core.</summary>
    [Test]
    public async Task CardedAiLeavesTheDeedInTheCore()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var (ship, ai, core, card) = MakeAiShip(entMan, map);
            var seat = containers.GetContainer(core, StationAiCoreComponent.Container);
            var intellicard = entMan.SpawnAttachedTo("Intellicard", map.GridCoords);

            Assert.That(containers.Remove(ai, seat), Is.True);
            Assert.That(containers.Insert(ai, containers.GetContainer(intellicard, StationAiHolderComponent.Container)), Is.True);
            Assert.That(entMan.System<WGAiDeedSystem>().TryGetStored(core, out var stored) && stored == card, Is.True, "The card left with the AI.");
            Assert.That(Owns(entMan, ai, ship), Is.False, "An AI on an intellicard shouldn't own the ship.");

            containers.Remove(ai, containers.GetContainer(intellicard, StationAiHolderComponent.Container));
            Assert.That(containers.Insert(ai, seat), Is.True);
            Assert.That(Owns(entMan, ai, ship), Is.True, "Back in the core, the AI should own the ship again.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Nothing makes a second card: not asking for it again, a ship repair's blueprint or a saved copy of the ship.</summary>
    [Test]
    public async Task ThereIsOnlyOneCard()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var (ship, ai, _, card) = MakeAiShip(entMan, map);
            Assert.That(entMan.System<WGAiDeedServerSystem>().TryIssue(ai, out var again) && again == card, Is.True);

            entMan.System<ShipRepairSystem>().GenerateRepairData(ship);
            Assert.That(entMan.GetComponent<ShipRepairDataComponent>(ship).EntityPalette.Select(proto => proto.ToString()),
                Has.None.EqualTo("WGAiDeedCard"), "A ship repair would print the deed.");

            Assert.That(entMan.System<ShipyardSystem>().TrySaveShip(ship, out var copy), Is.True);
            Assert.That(copy, Does.Contain("PlayerStationAiVessel").And.Not.Contain("WGAiDeedCard"), "A copy of the ship carries a deed.");
            Assert.That(CountCards(entMan), Is.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A player who comes back as a person under the AI's name can't have the card voided or its deed moved, not even once
    /// the card is gone and only someone's copy is left.
    /// </summary>
    [Test]
    public async Task IdReissueLeavesTheDeedAlone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var before = pair.Player!.AttachedEntity;

        await server.WaitAssertion(() =>
        {
            var (ship, _, _, card) = MakeAiShip(entMan, map);
            var person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, person);
            entMan.System<IdCardOwnerSystem>().Stamp(card, person);
            entMan.System<ShipOwnershipSystem>().RegisterShipOwnership(ship, pair.Player!);
            var bought = entMan.EnsureComponent<WGAiBoughtShipComponent>(ship);
            bought.Buyer = pair.Player!.UserId;

            Assert.That(entMan.System<WGIdReissueSystem>().TryQuote(ship, person, 1000f, TimeSpan.Zero, out var quote, out _), Is.False,
                $"The dealer would void {quote?.Lost.Count} card(s) and move {quote?.Near.Count} deed(s).");
            Assert.That(entMan.System<WGShipAccessSystem>().IsDeedFor(card, ship), Is.True);

            // With an ID of their own to reprint, and the ship under their name.
            var reissue = entMan.System<WGIdReissueSystem>();
            var name = entMan.GetComponent<MetaDataComponent>(person).EntityName;
            var lostId = entMan.SpawnAttachedTo("PassengerIDCard", map.GridCoords);
            reissue.Remember(pair.Player!.UserId, name, lostId);
            entMan.DeleteEntity(lostId);
            var shipDeed = entMan.EnsureComponent<ShuttleDeedComponent>(ship);
#pragma warning disable RA0002
            shipDeed.ShuttleOwner = name;
#pragma warning restore RA0002
            Assert.That(ShipsMoved(), Is.Zero, "A reissue would move the deed on the AI's card.");
            entMan.DeleteEntity(card);
            Assert.That(ShipsMoved(), Is.Zero, "A reissue would bring back a deed whose card is gone, and void the copies.");
            bought.Buyer = null;
            Assert.That(ShipsMoved(), Is.EqualTo(1), "Precondition: any other ship's deed comes back with the ID.");

            int ShipsMoved()
            {
                Assert.That(reissue.TryQuote(person, person, 1000f, TimeSpan.Zero, out var offer, out var error), Is.True, error);
                return offer!.Near.Count + offer.Distant;
            }

            server.PlayerMan.SetAttachedEntity(pair.Player!, before);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Makes the test map's grid a ship whose AI holds its deed on a card in its core.</summary>
    private static (EntityUid Ship, EntityUid Ai, EntityUid Core, EntityUid Card) MakeAiShip(IEntityManager entMan, TestMapData map,
        string proto = "PlayerStationAiVessel")
    {
        var ship = map.Grid.Owner;
        var ai = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords, proto);
        Assert.That(entMan.System<WGAiDeedServerSystem>().TryIssue(ai, out var card), Is.True, "The core got no card.");
        Assert.That(entMan.System<WGAiDeedSystem>().TryGetCore(ai, out var core), Is.True);
        // The test server may have no records service to file the AI with.
        if (entMan.GetComponent<StationRecordKeyStorageComponent>(card).Key == null)
            entMan.System<StationRecordKeyStorageSystem>().AssignKey(card, new StationRecordKey(77, map.MapUid));
        ShipAccessTest.GiveDeed(entMan, card, ship);
        entMan.EnsureComponent<WGShipAccessComponent>(ship);
        return (ship, ai, core, card);
    }

    private static bool Owns(IEntityManager entMan, EntityUid user, EntityUid ship) => entMan.System<WGShipAccessSystem>().IsOwner(user, ship);

    private static int CountCards(IEntityManager entMan)
    {
        var count = 0;
        var cards = entMan.AllEntityQueryEnumerator<WGAiDeedCardComponent>();
        while (cards.MoveNext(out _, out _))
            count++;
        return count;
    }
}
