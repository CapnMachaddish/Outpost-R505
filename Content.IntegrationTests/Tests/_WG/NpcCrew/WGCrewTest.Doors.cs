#nullable enable
using System;
using System.Numerics;
using System.Linq;
using System.Collections.Generic;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.ShipAccess;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Content.Shared._Mono.CCVar;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.ShipPa;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Movement.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Prying.Components;
using Content.Shared.StationRecords;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>Navigation opens authorized readers normally, and only pries denied readers when enabled.</summary>
    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public async Task CrewUsesAccessBeforePrying(bool allowed, bool pry)
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        var echo = config.GetCVar(MonoCVars.AreaEchoEnabled);
        await Client.WaitPost(() => config.SetCVar(MonoCVars.AreaEchoEnabled, false));
        try
        {
            var deck = await CreateDeck(new Vector2(6f, 0f), 9, gravity: true);
            var crewSystem = Server.System<WGCrewSystem>();
            var readers = Server.System<AccessReaderSystem>();
            Server.System<CrewDoorProbeSystem>();
            EntityUid crew = default, door = default;
            await Server.WaitPost(() =>
            {
                for (var y = 0; y < 9; y++)
                {
                    if (y != 4)
                        SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(4.5f, y + 0.5f)));
                }
                door = SEntMan.SpawnAtPosition(TestDock, new EntityCoordinates(deck, new Vector2(4.5f, 4.5f)));
                SEntMan.GetComponent<DoorComponent>(door).BumpOpen = false;
                // Home doors bypass readers. Firelocks still check the crewman's access.
                SEntMan.EnsureComponent<FirelockComponent>(door).Powered = true;
                SEntMan.EnsureComponent<CrewDoorProbeComponent>(door);
                Assert.That(readers.GetMainAccessReader(door, out var reader), Is.True);
                readers.SetAccesses(reader!.Value, reader.Value.Comp, new List<ProtoId<AccessLevelPrototype>> { "Engineering" });
                crew = crewSystem.SpawnCrewman(WGCrewRoles.Deckhand,
                    new EntityCoordinates(deck, new Vector2(2.5f, 4.5f)), "doors")!.Value;
                // This fixture tests tag access and prying, not the automatically issued ship credential.
                Server.System<InventorySystem>().TryUnequip(crew, "id", silent: true, force: true);
                // The test dock has power. Bare hands can only pry an unpowered door.
                var jaws = SEntMan.SpawnAtPosition("JawsOfLife", new EntityCoordinates(deck, new Vector2(2.5f, 4.5f)));
                Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(crew, jaws), Is.True);
                if (allowed)
                    Server.System<SharedAccessSystem>().TrySetTags(crew, new[] { new ProtoId<AccessLevelPrototype>("Engineering") });
                var htn = SEntMan.GetComponent<HTNComponent>(crew);
                htn.Blackboard.SetValue("NavPry", pry);
                htn.Blackboard.SetValue("IdleRange", 0.1f);
                SEntMan.GetComponent<WGCrewComponent>(crew).PostRange = 0.25f;
                RemoveCrewJetpack(crew);
                SEntMan.EnsureComponent<ShipAlertComponent>(deck).GeneralQuarters = true;
                crewSystem.SetPost(crew, new EntityCoordinates(deck, new Vector2(6.5f, 4.5f)));
                Assert.That(readers.IsAllowed(crew, door), Is.EqualTo(allowed));
            });

            if (allowed || pry)
                await WaitUntil(() => SEntMan.GetComponent<TransformComponent>(crew).LocalPosition.X > 5.2f,
                    900, () => $"Crew should pass the reader door (access={allowed}, pry={pry}). {DescribeCrewDoor(crew, door)}");
            else
                await RunTicks(300);

            await Server.WaitAssertion(() =>
            {
                var attempts = SEntMan.GetComponent<CrewDoorProbeComponent>(door).PryAttempts;
                if (!allowed && pry)
                    Assert.That(attempts, Is.GreaterThan(0), "Denied crew with NavPry should use ordinary prying.");
                else
                    Assert.That(attempts, Is.Zero, "Authorized crew and crew without NavPry must not pry.");
                if (!allowed && !pry)
                {
                    Assert.That(SEntMan.GetComponent<TransformComponent>(crew).LocalPosition.X, Is.LessThan(4f));
                    Assert.That(SEntMan.GetComponent<DoorComponent>(door).State, Is.Not.EqualTo(DoorState.Open));
                }
            });
        }
        finally
        {
            await Client.WaitPost(() => config.SetCVar(MonoCVars.AreaEchoEnabled, echo));
        }
    }

    /// <summary>
    /// A door sent back while it moves ends as solid as it looks: a crewman leaning on a port that shuts opens it again,
    /// and a ship that docked then had an open port nobody could walk through.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task DoorSentBackMidwayIsAsSolidAsItLooks(bool reopened)
    {
        var deck = await CreateDeck(new Vector2(6f, 0f), 5, gravity: true);
        var doors = Server.System<SharedDoorSystem>();
        EntityUid uid = default;
        DoorComponent door = default!;
        await Server.WaitPost(() =>
        {
            uid = SEntMan.SpawnAtPosition(TestDock, new EntityCoordinates(deck, new Vector2(2.5f, 2.5f)));
            door = SEntMan.GetComponent<DoorComponent>(uid);
            doors.StartOpening(uid, door);
        });
        if (reopened)
        {
            await StepUntil(() => door.State == DoorState.Open);
            await Server.WaitPost(() => doors.StartClosing(uid, door));
        }

        // Past the point where it turns solid, or stops being so, and not yet done.
        await StepUntil(() => door.Partial);
        await Server.WaitAssertion(() =>
        {
            Assert.That(door.State, Is.EqualTo(reopened ? DoorState.Closing : DoorState.Opening));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(uid).CanCollide, Is.EqualTo(reopened));
            if (reopened)
                doors.StartOpening(uid, door);
            else
                doors.StartClosing(uid, door);
        });

        var end = reopened ? DoorState.Open : DoorState.Closed;
        await StepUntil(() => door.State == end);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(uid).CanCollide, Is.EqualTo(!reopened), $"The door is {end}."));

        async Task StepUntil(Func<bool> reached)
        {
            for (var i = 0; i < Ticks(3) && !reached(); i++)
                await RunTicks(1);
            Assert.That(reached(), Is.True, $"The door is {door.State}, partial {door.Partial}.");
        }
    }

    /// <summary>
    /// A door sent back shut before it had opened, and bolted before it is shut, ends open. It can be walked through
    /// then, though it was solid all along.
    /// </summary>
    [Test]
    public async Task DoorBoltedWhileSentBackIsNotSolid()
    {
        var deck = await CreateDeck(new Vector2(6f, 0f), 5, gravity: true);
        var doors = Server.System<SharedDoorSystem>();
        EntityUid uid = default;
        DoorComponent door = default!;
        await Server.WaitPost(() =>
        {
            uid = SEntMan.SpawnAtPosition(TestDock, new EntityCoordinates(deck, new Vector2(2.5f, 2.5f)));
            door = SEntMan.GetComponent<DoorComponent>(uid);
        });
        // Bolts drop only with power, and a new door has none until the power system's next pass.
        await WaitUntil(() => Server.System<SharedPowerReceiverSystem>().IsPowered(uid), Ticks(3), () => "The door never got power.");
        await Server.WaitAssertion(() =>
        {
            doors.StartOpening(uid, door);
            doors.StartClosing(uid, door);
            var bolts = SEntMan.GetComponent<DoorBoltComponent>(uid);
            doors.SetBoltsDown((uid, bolts), true);
            Assert.That(bolts.BoltsDown, Is.True, "The door has power to drop its bolts.");
            Assert.That(door.State, Is.EqualTo(DoorState.Closing));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(uid).CanCollide, Is.True, "It never opened, so it is solid.");
        });

        for (var i = 0; i < Ticks(3) && door.State == DoorState.Closing; i++)
            await RunTicks(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(door.State, Is.EqualTo(DoorState.Open), "The bolts keep it from shutting.");
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(uid).CanCollide, Is.False, "The open door is solid.");
        });
    }

    /// <summary>
    /// A crewman flying his jetpack over a deck with no gravity is stopped by a table as a walking one is. In the air he
    /// would pass over it, and over machines and railings, and stop where no path leads out.
    /// </summary>
    [Test]
    public async Task FlyingCrewAreStoppedByWhatTheyWouldClimb()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(6f, 0f), 11, gravity: false);
        await RunTicks(30);
        var physics = Server.System<SharedPhysicsSystem>();
        EntityUid crew = default;
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            for (var y = 0; y < 11; y++)
                SEntMan.SpawnAtPosition("Table", new EntityCoordinates(deck, new Vector2(7.5f, y + 0.5f)));
            crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(2.5f, 5.5f)), "flight")!.Value;
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(crew, "suitstorage", out var pack)
                && SEntMan.HasComponent<JetpackComponent>(pack.Value), Is.True, "He wears a jetpack.");
        });

        // Rocked to and fro he is adrift, so he lights the pack.
        var lit = false;
        for (var i = 0; i < Ticks(10) && !lit; i++)
        {
            var push = new Vector2(0f, i % 2 == 0 ? 2f : -2f);
            await Server.WaitPost(() => physics.SetLinearVelocity(crew, push));
            await RunTicks(1);
            await Server.WaitPost(() => lit = SEntMan.HasComponent<JetpackUserComponent>(crew));
        }

        Assert.That(lit, Is.True, "Adrift on a deck with no gravity he flies.");
        var furthest = 0f;
        for (var i = 0; i < Ticks(4); i++)
        {
            await Server.WaitPost(() => physics.SetLinearVelocity(crew, new Vector2(3f, 0f)));
            await RunTicks(1);
            await Server.WaitPost(() => furthest = MathF.Max(furthest, SEntMan.GetComponent<TransformComponent>(crew).LocalPosition.X));
        }

        Assert.That(furthest, Is.GreaterThan(6f), "He reached the tables.");
        Assert.That(furthest, Is.LessThan(7.2f), "The tables stopped him.");
    }

    /// <summary>Keep the wall from being bypassed by flying around the edge of the deck.</summary>
    private void RemoveCrewJetpack(EntityUid crew)
    {
        if (Server.System<InventorySystem>().TryGetSlotEntity(crew, "suitstorage", out var pack)
            && SEntMan.HasComponent<JetpackComponent>(pack.Value))
            SEntMan.DeleteEntity(pack.Value);
    }

    private string DescribeCrewDoor(EntityUid crew, EntityUid door)
    {
        var position = SEntMan.GetComponent<TransformComponent>(crew).LocalPosition;
        var state = SEntMan.GetComponent<DoorComponent>(door).State;
        var attempts = SEntMan.GetComponent<CrewDoorProbeComponent>(door).PryAttempts;
        var velocity = SEntMan.GetComponent<PhysicsComponent>(crew).LinearVelocity;
        var path = SEntMan.TryGetComponent<NPCSteeringComponent>(crew, out var steering)
            ? $"flags={steering.Flags} status={steering.Status} nodes={steering.CurrentPath.Count} failures={steering.FailedPathCount} goal={steering.Coordinates} path=[{string.Join(";", steering.CurrentPath.Select(poly => $"{poly.Box}:{poly.Data.Flags}:{poly.Data.IsFreeSpace}"))}]"
            : "no steering";
        return $"pos={position} velocity={velocity} door={state} pries={attempts} {path} {Describe(crew)}";
    }

    /// <summary>Spawned crew carry revocable ship credentials; boarding another ship does not grant access.</summary>
    [Test]
    public async Task CrewShipAccessFollowsItsCard()
    {
        var crewSystem = Server.System<WGCrewSystem>();
        var access = Server.System<WGShipAccessSystem>();
        var ships = Server.System<WGShipAccessServerSystem>();
        var readers = Server.System<AccessReaderSystem>();
        var inventory = Server.System<InventorySystem>();
        var deck = await CreateDeck(new Vector2(6f, 0f), 9, gravity: true);
        var otherDeck = await CreateDeck(new Vector2(20f, 0f), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var ship = SEntMan.EnsureComponent<WGShipAccessComponent>(deck);
            ship.Locked = true;
            var other = SEntMan.EnsureComponent<WGShipAccessComponent>(otherDeck);
            other.Locked = true;
            var door = SEntMan.SpawnAtPosition(TestDock, new EntityCoordinates(deck, new Vector2(4.5f, 4.5f)));
            var otherDoor = SEntMan.SpawnAtPosition(TestDock, new EntityCoordinates(otherDeck, new Vector2(2.5f, 2.5f)));
            var crew = crewSystem.SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(3.5f, 4.5f)), "crew")!.Value;
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            ships.RefreshShip((otherDeck, other));
            Assert.That(access.TryGetWornCard(crew, out var card), Is.True);
            Assert.That(access.TryGetKey(card, out var key), Is.True);
            Assert.That(ship.AllowList, Has.Count.EqualTo(1));
            Assert.That(readers.IsAllowed(crew, door), Is.True);
            Assert.That(readers.IsAllowed(crew, otherDoor), Is.False);

            Assert.That(inventory.TryUnequip(crew, "id", silent: true, force: true), Is.True);
            Assert.That(readers.IsAllowed(crew, door), Is.False, "Access is carried by the ID, not the NPC type.");
            Assert.That(inventory.TryEquip(crew, card, "id", silent: true, force: true), Is.True);
            Assert.That(readers.IsAllowed(crew, door), Is.True);
            Assert.That(ships.RemoveEntry((deck, ship), key), Is.True);
            crewSystem.SetDuty(crew, WGCrewDuties.Guard);
            Assert.That(readers.IsAllowed(crew, door), Is.False, "Changing duties must not re-enroll a revoked card.");
            Server.System<SharedTransformSystem>().SetCoordinates(crew,
                new EntityCoordinates(otherDeck, new Vector2(1.5f, 2.5f)));
            crewSystem.SetDuty(crew, WGCrewDuties.Guard);
            Assert.That(other.AllowList, Is.Empty, "Walking aboard another ship must never enroll crew there.");
            Assert.That(readers.IsAllowed(crew, otherDoor), Is.False);
        });
    }

    /// <summary>Death holds a crewman's card and door lists off the ship; revival restores both, and a swapped card replaces the old.</summary>
    [Test]
    public async Task CrewAccessSurvivesDeathAndCardSwaps()
    {
        var crewSystem = Server.System<WGCrewSystem>();
        var access = Server.System<WGShipAccessSystem>();
        var ships = Server.System<WGShipAccessServerSystem>();
        var inventory = Server.System<InventorySystem>();
        var mobs = Server.System<MobStateSystem>();
        var deck = await CreateDeck(new Vector2(6f, 0f), 9, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var ship = SEntMan.EnsureComponent<WGShipAccessComponent>(deck);
            var door = SEntMan.SpawnAtPosition(TestDock, new EntityCoordinates(deck, new Vector2(4.5f, 4.5f)));
            var crew = crewSystem.SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(3.5f, 4.5f)), "crew")!.Value;
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            Assert.That(access.TryGetWornCard(crew, out var card), Is.True);
            Assert.That(access.TryGetKey(card, out var key), Is.True);
            Assert.That(ships.SetDoorPlayer((deck, ship), door, key, true), Is.True);
            ship.AllowList.Single().Builder = true;
            var rule = SEntMan.GetComponent<WGDoorAccessRuleComponent>(door);

            mobs.ChangeMobState(crew, MobState.Dead);
            Assert.That(ship.AllowList, Is.Empty, "A dead crewman's card opens nothing.");
            Assert.That(rule.Players, Is.Empty);

            mobs.ChangeMobState(crew, MobState.Alive);
            Assert.That(ship.AllowList.Select(e => e.Key), Is.EqualTo(new[] { key }), "Revival restores the card.");
            Assert.That(ship.AllowList.Single().Builder, Is.True, "Its entry comes back as it was.");
            Assert.That(rule.Players, Does.Contain(key), "Revival restores the door lists the card was on.");

            // Card A comes off him while he is down and card B goes on; revived, only B stays listed.
            mobs.ChangeMobState(crew, MobState.Critical);
            Assert.That(inventory.TryUnequip(crew, "id", silent: true, force: true), Is.True);
            var swapped = SEntMan.SpawnAtPosition("PassengerIDCard", new EntityCoordinates(deck, new Vector2(3.5f, 4.5f)));
            Server.System<StationRecordKeyStorageSystem>().AssignKey(swapped, new StationRecordKey(9001, deck));
            Assert.That(inventory.TryEquip(crew, swapped, "id", silent: true, force: true), Is.True);
            Assert.That(access.TryGetKey(swapped, out var swappedKey), Is.True);
            mobs.ChangeMobState(crew, MobState.Alive);
            Assert.That(ship.AllowList.Select(e => e.Key), Is.EqualTo(new[] { swappedKey }), "The card he lost comes off.");

            mobs.ChangeMobState(crew, MobState.Dead);
            Assert.That(ship.AllowList, Is.Empty, "Death holds off the card he now wears.");
        });
    }
}

/// <summary>Counts pry attempts on a test door.</summary>
[RegisterComponent]
public sealed partial class CrewDoorProbeComponent : Component
{
    public int PryAttempts;
}

/// <summary>Observes ordinary prying without changing its outcome.</summary>
public sealed class CrewDoorProbeSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CrewDoorProbeComponent, BeforePryEvent>(OnPry);
    }

    private void OnPry(Entity<CrewDoorProbeComponent> ent, ref BeforePryEvent args) => ent.Comp.PryAttempts++;
}
