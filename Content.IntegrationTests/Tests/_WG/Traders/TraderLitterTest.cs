#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Traders;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.Traders;
using Content.Shared.Access.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Traders;

/// <summary>Traders clear abandoned receipts and NPC cards, and nothing a player could miss.</summary>
[TestFixture]
[TestOf(typeof(TraderLitterSystem))]
public sealed class TraderLitterTest : GameTest
{
    private const string TraderProto = "WGTraderTools";
    private const string CardProto = "PassengerIDCard";
    private const string Npc = "WGTestLitterNpc";
    private const string PdaNpc = "WGTestLitterPdaNpc";

    [TestPrototypes]
    private const string Prototypes = @"
- type: startingGear
  id: WGTestLitterGear
  equipment:
    id: PassengerIDCard

- type: startingGear
  id: WGTestLitterPdaGear
  equipment:
    id: PassengerPDA

- type: entity
  id: WGTestLitterNpc
  parent: MobHuman
  components:
  - type: Loadout
    prototypes: [ WGTestLitterGear ]

- type: entity
  id: WGTestLitterPdaNpc
  parent: MobHuman
  components:
  - type: Loadout
    prototypes: [ WGTestLitterPdaGear ]
";

    private float _litterTime;
    private float _cardTime;

    [SetUp]
    public async Task ShortTimes()
    {
        await Server.WaitPost(() =>
        {
            _litterTime = Server.CfgMan.GetCVar(TraderCVars.LitterTime);
            _cardTime = Server.CfgMan.GetCVar(TraderCVars.NpcCardTime);
            Server.CfgMan.SetCVar(TraderCVars.LitterTime, 1f);
            Server.CfgMan.SetCVar(TraderCVars.NpcCardTime, 1f);
        });
    }

    [TearDown]
    public async Task UsualTimes()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(TraderCVars.LitterTime, _litterTime);
            Server.CfgMan.SetCVar(TraderCVars.NpcCardTime, _cardTime);
        });
    }

    [Test]
    public async Task ReceiptsAreCleared()
    {
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        EntityUid left = default;
        EntityUid carried = default;
        EntityUid elsewhere = default;
        await Server.WaitAssertion(() =>
        {
            var trader = SEntMan.SpawnAttachedTo(TraderProto, map.GridCoords);
            var comp = SEntMan.GetComponent<TraderComponent>(trader);
            var traders = SEntMan.System<TraderSystem>();
            left = traders.PrintReceipt((trader, comp), "Receipt", "One");
            carried = traders.PrintReceipt((trader, comp), "Receipt", "Two");
            elsewhere = traders.PrintReceipt((trader, comp), "Receipt", "Three");

            var customer = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(customer, carried), Is.True);
            SEntMan.System<SharedTransformSystem>().SetMapCoordinates(elsewhere, Far(map.GridCoords));
        });

        await SweepAfterTime();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(left), Is.False, "The receipt on the counter should be gone.");
            Assert.That(SEntMan.EntityExists(carried), Is.True, "A carried receipt is its holder's.");
            Assert.That(SEntMan.EntityExists(elsewhere), Is.True, "A receipt taken elsewhere is left alone.");

            // Put back down by the trader, it gets the full time again.
            SEntMan.System<SharedContainerSystem>().TryRemoveFromContainer(carried, force: true);
            SEntMan.System<TraderLitterSystem>().Sweep();
        });
        Assert.That(SEntMan.EntityExists(carried), Is.True, "The time starts again when it is put down.");

        await SweepAfterTime();
        Assert.That(SEntMan.EntityExists(carried), Is.False);
    }

    [Test]
    public async Task CounterClearsOnlySpareNpcCards()
    {
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        EntityUid spare = default, worn = default, held = default, locked = default, renamed = default,
            deeded = default, owned = default, plain = default, pda = default, filledPda = default;
        await Server.WaitAssertion(() =>
        {
            SEntMan.SpawnAttachedTo(TraderProto, map.GridCoords);
            spare = NpcItem(Npc, map.GridCoords);
            worn = NpcItem(Npc, map.GridCoords, drop: false);

            held = NpcItem(Npc, map.GridCoords);
            var customer = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(customer, held), Is.True);

            locked = NpcItem(Npc, map.GridCoords);
            var locker = SEntMan.SpawnAttachedTo("LockerSteel", map.GridCoords);
            Assert.That(SEntMan.System<SharedEntityStorageSystem>().Insert(locked, locker), Is.True);

            renamed = NpcItem(Npc, map.GridCoords);
            Assert.That(SEntMan.System<SharedIdCardSystem>().TryChangeFullName(renamed, "Somebody Else"), Is.True);

            // Even after the ship is sold and the deed is off it.
            deeded = NpcItem(Npc, map.GridCoords);
            SEntMan.AddComponent<ShuttleDeedComponent>(deeded);
            SEntMan.RemoveComponent<ShuttleDeedComponent>(deeded);

            owned = NpcItem(Npc, map.GridCoords);
            SEntMan.AddComponent<IdCardOwnerComponent>(owned);

            plain = SEntMan.SpawnAttachedTo(CardProto, map.GridCoords);

            pda = NpcItem(PdaNpc, map.GridCoords);
            filledPda = NpcItem(PdaNpc, map.GridCoords);
            var slots = SEntMan.System<SharedContainerSystem>();
            Assert.That(slots.TryGetContainer(filledPda, "PDA-pen", out var pen), Is.True);
            slots.EmptyContainer(pen!, force: true);
            Assert.That(slots.Insert(SEntMan.SpawnAttachedTo("Pen", map.GridCoords), pen!), Is.True);
        });

        await SweepAfterTime();
        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.EntityExists(spare), Is.False, "An NPC's card left at the counter.");
            Assert.That(SEntMan.EntityExists(pda), Is.False, "An NPC's PDA with nothing added.");
            Assert.That(SEntMan.EntityExists(worn), Is.True, "Worn.");
            Assert.That(SEntMan.EntityExists(held), Is.True, "In a hand.");
            Assert.That(SEntMan.EntityExists(locked), Is.True, "In a locker.");
            Assert.That(SEntMan.EntityExists(renamed), Is.True, "Renamed.");
            Assert.That(SEntMan.EntityExists(deeded), Is.True, "Held a deed.");
            Assert.That(SEntMan.EntityExists(owned), Is.True, "Stamped to a player.");
            Assert.That(SEntMan.EntityExists(plain), Is.True, "Never an NPC's.");
            Assert.That(SEntMan.EntityExists(filledPda), Is.True, "Somebody's pen is in it.");
        });
    }

    /// <summary>A cyborg card nobody used is cleared once the module it came with is gone.</summary>
    [Test]
    public async Task CounterClearsAbandonedCyborgCards()
    {
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        EntityUid abandoned = default, fitted = default, stamped = default;
        await Server.WaitAssertion(() =>
        {
            SEntMan.SpawnAttachedTo(TraderProto, map.GridCoords);
            abandoned = CyborgCard(map.GridCoords, deleteModule: true);
            fitted = CyborgCard(map.GridCoords, deleteModule: false);
            stamped = CyborgCard(map.GridCoords, deleteModule: true);
            SEntMan.AddComponent<IdCardOwnerComponent>(stamped);
        });

        await SweepAfterTime();
        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.EntityExists(abandoned), Is.False, "Unused, and its module is gone.");
            Assert.That(SEntMan.EntityExists(fitted), Is.True, "Its module still exists.");
            Assert.That(SEntMan.EntityExists(stamped), Is.True, "Somebody's.");
        });
    }

    /// <summary>Takes the card out of a new gripper module.</summary>
    private EntityUid CyborgCard(EntityCoordinates coordinates, bool deleteModule)
    {
        var containers = SEntMan.System<SharedContainerSystem>();
        var module = SEntMan.SpawnAttachedTo("WGBorgModuleGripper", coordinates);
        var stowed = containers.GetContainer(module, "nf-droppable-items");
        var card = stowed.ContainedEntities.Single(SEntMan.HasComponent<WGBorgIdCardComponent>);
        Assert.That(containers.Remove(card, stowed), Is.True);
        if (deleteModule)
            SEntMan.DeleteEntity(module);

        return card;
    }

    [Test]
    public async Task DroppedCardsWaitForPlayersToLeave()
    {
        Assert.That(ServerSession, Is.Not.Null, "This test needs a connected pair.");
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        var minds = SEntMan.System<SharedMindSystem>();
        EntityUid card = default;
        EntityUid player = default;
        await Server.WaitPost(() =>
        {
            minds.WipeMind(ServerSession!.ContentData()?.Mind);
            player = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(ServerSession!.UserId).Owner, player);
            card = NpcItem(Npc, map.GridCoords);
        });

        await SweepAfterTime();
        Assert.That(SEntMan.EntityExists(card), Is.True, "A player is in sight of it.");

        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetMapCoordinates(player, Far(map.GridCoords)));
        await SweepAfterTime();
        Assert.That(SEntMan.EntityExists(card), Is.False, "Nobody has been near it.");
    }

    /// <summary>A player who takes over an NPC's body keeps the card it was made with.</summary>
    [Test]
    public async Task TakenOverBodyKeepsItsCard()
    {
        Assert.That(ServerSession, Is.Not.Null, "This test needs a connected pair.");
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        var minds = SEntMan.System<SharedMindSystem>();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo(Npc, map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(body, "id", out var card), Is.True);
            Assert.That(SEntMan.HasComponent<TraderLitterComponent>(card!.Value), Is.True);

            minds.WipeMind(ServerSession!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(ServerSession!.UserId).Owner, body);
            Assert.That(SEntMan.HasComponent<TraderLitterComponent>(card.Value), Is.False);
        });
    }

    /// <summary>Spawns an NPC and takes what it wears in its ID slot, which then lies on the floor.</summary>
    private EntityUid NpcItem(string npc, EntityCoordinates coordinates, bool drop = true)
    {
        var inventory = SEntMan.System<InventorySystem>();
        var body = SEntMan.SpawnAttachedTo(npc, coordinates);
        Assert.That(inventory.TryGetSlotEntity(body, "id", out var item), Is.True, "The NPC has no card.");
        if (drop)
            Assert.That(inventory.TryUnequip(body, "id", silent: true, force: true), Is.True);

        return item!.Value;
    }

    private MapCoordinates Far(EntityCoordinates coordinates)
    {
        return SEntMan.System<SharedTransformSystem>().ToMapCoordinates(coordinates).Offset(200f, 0f);
    }

    /// <summary>One sweep to notice what lies where, and one after its time is up.</summary>
    private async Task SweepAfterTime()
    {
        await Server.WaitPost(() => SEntMan.System<TraderLitterSystem>().Sweep());
        await RunSeconds(1.5f);
        await Server.WaitPost(() => SEntMan.System<TraderLitterSystem>().Sweep());
        await RunTicksSync(2);
    }
}
