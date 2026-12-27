#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Hailing;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.Hailing;
using Content.Shared._WG.Newbie;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>NPC ships never board a new player's ship: none picks one, and one that gets the tag mid-run is let go.</summary>
public sealed partial class WGEncounterTest
{
    /// <summary>Tags a ship as a new player's for good: its owner is offline, so the refresh keeps the tag as it was.</summary>
    private void TagNewbieShip(EntityUid ship)
    {
        SEntMan.EnsureComponent<ShipOwnershipComponent>(ship).OwnerUserId = new NetUserId(Guid.NewGuid());
        SEntMan.EnsureComponent<WGNewbieShipComponent>(ship).OwnerTagged = true;
    }

    private void UntagNewbieShip(EntityUid ship)
    {
        SEntMan.RemoveComponent<WGNewbieShipComponent>(ship);
        SEntMan.RemoveComponent<ShipOwnershipComponent>(ship);
    }

    /// <summary>A hunter with the test player's ship 1500 m off, tagged or not.</summary>
    private (EntityUid Encounter, WGEncounterShipState Hunter, EntityUid Ship) StartNewbieHunt(Vector2 at, bool tagged)
    {
        var ship = ClampDeck(at).Grid;
        Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, new EntityCoordinates(ship, new Vector2(1.5f, 0.5f)));
        if (tagged)
            TagNewbieShip(ship);

        var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(WGTestEncounterHunterProto);
        Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype,
            new MapCoordinates(at + new Vector2(-1500f, 0f), MapData.MapId), out var encounter), Is.True);
        return (encounter, SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["hunter"], ship);
    }

    /// <summary>
    /// Holds a crewman where he is. Without gravity one caught mid-step drifts off a bare deck, and is then no longer
    /// aboard it.
    /// </summary>
    private void Pin(EntityUid crewman)
    {
        Server.System<SharedPhysicsSystem>().SetBodyType(crewman, BodyType.Static);
    }

    /// <summary>What a raider is up to with a ship, for a wait or a check that failed.</summary>
    private string RaiderState(EntityUid encounter, WGEncounterShipState raider, EntityUid ship)
    {
        var crew = new List<string>();
        var query = SEntMan.EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var member, out var xform))
        {
            if (member.Group != raider.Group)
                continue;

            var flying = SEntMan.TryGetComponent<WGPilotDutyComponent>(uid, out var pilot)
                ? $", {pilot.Orders}, at helm {pilot.AtHelm}, docked {pilot.Docked}"
                : string.Empty;
            crew.Add($"{member.Role} {member.Duty} on {xform.GridUid} at {xform.LocalPosition}, alive {Server.System<MobStateSystem>().IsAlive(uid)}{flying}");
        }

        return $"ship {ship}, tagged {SEntMan.HasComponent<WGNewbieShipComponent>(ship)}, raider {raider.Grid}, prey {raider.Prey}, "
            + $"docked {Server.System<DockingSystem>().AreGridsDocked(raider.Grid, ship)}, boarded {raider.Boarded}, landed {raider.Landed}, "
            + $"raid ends {raider.RaidEnds}, resolved {SEntMan.GetComponent<WGEncounterComponent>(encounter).Resolution}, "
            + $"queue {Server.System<WGCrewObjectiveSystem>().QueueStatus(raider.Grid, raider.Group)}, "
            + $"alerted {Server.System<WGCrewAlertSystem>().IsAlerted(raider.Grid, raider.Group)}, "
            + $"takes it for an intruder {Server.System<WGCrewSecuritySystem>().IsHostileDockingTarget(raider.Grid, raider.Group, ship)}, "
            + $"extort {raider.Extort?.Phase} {raider.Extort?.Mark}, abduct {raider.Abduct?.Phase} {raider.Abduct?.Mark}; "
            + string.Join("; ", crew);
    }

    private async Task EndNewbieScene(EntityUid encounter, EntityUid ship)
    {
        await Server.WaitAssertion(() =>
        {
            Server.System<WGEncounterSystem>().End(encounter);
            SendPlayerHome(ship);
        });
        await RunTicks(10);
    }

    /// <summary>A hunter passes over a new player's ship, and goes for the same ship once it isn't one.</summary>
    [Test]
    public async Task HunterPassesOverANewbieShip()
    {
        (EntityUid Encounter, WGEncounterShipState Hunter, EntityUid Ship) scene = (default, default!, default);
        string State() => RaiderState(scene.Encounter, scene.Hunter, scene.Ship);
        await Server.WaitAssertion(() => scene = StartNewbieHunt(new Vector2(-65000, 65000), true));
        await RunTicks(400);
        await Server.WaitAssertion(() =>
        {
            Assert.That(scene.Hunter.Prey, Is.Null, $"It goes to board a new player's ship. {State()}");
            UntagNewbieShip(scene.Ship);
        });
        await WaitUntilServer(() => scene.Hunter.Prey == scene.Ship, 900, State);
        await EndNewbieScene(scene.Encounter, scene.Ship);
    }

    /// <summary>A hunter on its way drops a prey that gets the tag before it has docked, and holds.</summary>
    [Test]
    public async Task HunterDropsAPreyThatTurnsOutToBeANewbieShip()
    {
        (EntityUid Encounter, WGEncounterShipState Hunter, EntityUid Ship) scene = (default, default!, default);
        string State() => RaiderState(scene.Encounter, scene.Hunter, scene.Ship);
        await Server.WaitAssertion(() => scene = StartNewbieHunt(new Vector2(-66000, 66000), false));
        await WaitUntilServer(() => scene.Hunter.Prey == scene.Ship, 900, State);
        await Server.WaitAssertion(() => TagNewbieShip(scene.Ship));
        await WaitUntilServer(() => scene.Hunter.Prey == null, 900, State);
        await Server.WaitAssertion(() =>
        {
            var orders = Server.System<WGCrewObjectiveSystem>().Snapshot().Single(crew => crew.Group == scene.Hunter.Group).Objectives;
            Assert.That(orders.Select(order => order.Kind), Is.EqualTo(new[] { WGCrewObjectiveKind.Hold }), "The run at it is called off.");
            UntagNewbieShip(scene.Ship);
        });
        await WaitUntilServer(() => scene.Hunter.Prey == scene.Ship, 900, State);
        await EndNewbieScene(scene.Encounter, scene.Ship);
    }

    /// <summary>With its crew already aboard, a hunter keeps its prey whatever tag the ship gets.</summary>
    [Test]
    public async Task ATagDoesNotEndARaidWithTheCrewAboard()
    {
        (EntityUid Encounter, WGEncounterShipState Hunter, EntityUid Ship) scene = (default, default!, default);
        string State() => RaiderState(scene.Encounter, scene.Hunter, scene.Ship);
        await Server.WaitAssertion(() => scene = StartNewbieHunt(new Vector2(-67000, 67000), false));
        await WaitUntilServer(() => scene.Hunter.Prey == scene.Ship, 900, State);
        await Server.WaitAssertion(() =>
        {
            var boarder = EntityUid.Invalid;
            var crew = SEntMan.EntityQueryEnumerator<WGCrewComponent>();
            while (crew.MoveNext(out var uid, out var member))
            {
                if (member.Group == scene.Hunter.Group && member.Duty != WGCrewDuties.Pilot)
                    boarder = uid;
            }

            Assert.That(boarder.IsValid(), Is.True, "The hunter has a hand to send.");
            // Without a mind of his own, or he would walk home before the hunt next looks.
            SEntMan.RemoveComponent<Content.Server.NPC.HTN.HTNComponent>(boarder);
            Server.System<SharedTransformSystem>().SetCoordinates(boarder, new EntityCoordinates(scene.Ship, new Vector2(1.5f, 0.5f)));
            Pin(boarder);
            TagNewbieShip(scene.Ship);
        });
        await RunTicks(200);
        await Server.WaitAssertion(() => Assert.That(scene.Hunter.Prey, Is.EqualTo(scene.Ship), $"Changing pilots shook off a raid already aboard. {State()}"));
        await EndNewbieScene(scene.Encounter, scene.Ship);
    }

    /// <summary>
    /// An extorter gives up the hail to a mark that gets the tag while it rings, and doesn't board it. It asks nothing
    /// of a new player's ship after, and picks the same ship again once the tag is gone.
    /// </summary>
    [Test]
    public async Task ExtorterLetsANewbieShipGoAndMakesNoDemandOfOne()
    {
        var scene = await StartExtortion("WGTestExtorter", new Vector2(-44000, 44000), false);
        string State() => RaiderState(scene.Encounter, scene.Ship, scene.PlayerShip);
        await Server.WaitAssertion(() => TagNewbieShip(scene.PlayerShip));
        await WaitUntilServer(() => scene.Extort.Phase == WGExtortPhase.Roam, 300, State);
        await Server.WaitAssertion(() =>
        {
            Assert.That(scene.Extort.Mark, Is.Null, "The mark is let go.");
            Assert.That(scene.Extort.Raids, Is.Zero, "It boards a new player's ship.");
            Assert.That(scene.Extort.Tolls, Is.Zero);
            Assert.That(Server.System<HailingSystem>().GetState(scene.Helm), Is.Null, "The hail is hung up.");
            scene.Extort.NextMark = TimeSpan.Zero;
        });
        await RunTicks(400);
        await Server.WaitAssertion(() =>
        {
            Assert.That(scene.Extort.Phase, Is.EqualTo(WGExtortPhase.Roam), $"It goes after a new player's ship. {State()}");
            Assert.That(scene.Extort.Mark, Is.Null);
            UntagNewbieShip(scene.PlayerShip);
            scene.Extort.NextMark = TimeSpan.Zero;
        });
        await WaitUntilServer(() => scene.Extort.Mark == scene.PlayerShip, 900, State);
        await EndExtortion(scene);
    }

    /// <summary>
    /// A ship that got the tag since the extorter last looked is asked for no toll when it answers, and pays none when it
    /// picks to: the extorter hangs up at once.
    /// </summary>
    [Test]
    public async Task ANewbieShipPaysNoToll([Values] bool answered)
    {
        var scene = await StartExtortion("WGTestExtorter", new Vector2(-45000, answered ? 45000 : 51000), answered);
        await Server.WaitAssertion(() =>
        {
            var before = ExtortBalance();
            TagNewbieShip(scene.PlayerShip);
            if (answered)
                RaiseHelm(scene.Helm, new HailChooseMessage(WGEncounterSystem.ExtortPay));
            else
                Server.System<HailingSystem>().Answer(scene.Helm, SPlayer, true);

            Assert.That(ExtortBalance(), Is.EqualTo(before), "A new player's ship paid a toll.");
            Assert.That(scene.Extort.Tolls, Is.Zero);
            Assert.That(scene.Extort.Phase, Is.EqualTo(WGExtortPhase.Roam));
            Assert.That(scene.Extort.Mark, Is.Null);
            Assert.That(Server.System<HailingSystem>().GetState(scene.Helm), Is.Null, "The hail is hung up.");
        });
        await EndExtortion(scene);
    }

    /// <summary>
    /// Docked and with a guard sent, a hunter still lets go of a ship that gets the tag before he has crossed: he is
    /// called back and the raid is over.
    /// </summary>
    [Test]
    public async Task ATagBeforeTheBoardersCrossCallsThemBack()
    {
        var at = new Vector2(-68000, 68000);
        var prey = default((EntityUid Grid, EntityUid Dock, EntityUid Helm));
        EntityUid encounter = default, guard = default;
        await Server.WaitAssertion(() =>
        {
            prey = ClampDeck(at);
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, new EntityCoordinates(prey.Grid, new Vector2(1.5f, 0.5f)));
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(WGTestStealthBoarderProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype,
                new MapCoordinates(at + new Vector2(-1500f, 0f), MapData.MapId), out encounter), Is.True);
        });
        WGEncounterShipState Hunter() => SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["boarder"];
        string State() => RaiderState(encounter, Hunter(), prey.Grid);
        await WaitUntilServer(() => Hunter().Prey == prey.Grid, 900, State);

        // A ship that docks before the pilot has his order to dock with it is an intruder: he casts off and circles it.
        var security = Server.System<WGCrewSecuritySystem>();
        await WaitUntilServer(() => security.IsOutboundDock(Hunter().Grid, Hunter().Group, prey.Grid), 300, State);

        await Server.WaitAssertion(() =>
        {
            // Pinned at their posts, so nobody crosses however the looks fall. One caught off the deck would stand where
            // the prey is set down, and count as aboard it.
            var crew = SEntMan.EntityQueryEnumerator<WGCrewComponent>();
            while (crew.MoveNext(out var uid, out var member))
            {
                if (member.Group != Hunter().Group)
                    continue;

                if (member.Duty != WGCrewDuties.Pilot && member.Post is { } post)
                    Server.System<SharedTransformSystem>().SetCoordinates(uid, post);

                Pin(uid);
                if (member.Role == WGCrewRoles.Marine)
                    guard = uid;
            }

            Assert.That(guard.IsValid(), Is.True, "The boarder has a guard.");

            // The prey is set down port to port with the boarder, both at rest. A joint made any other way drags the two
            // hulls into each other, and a crewman where they overlap counts as aboard the prey.
            var transform = Server.System<SharedTransformSystem>();
            var docking = Server.System<DockingSystem>();
            var hunter = Hunter().Grid;
            var pose = docking.GetDockingConfig(prey.Grid, hunter);
            Assert.That(pose, Is.Not.Null, "The prey fits none of the boarder's ports.");
            var physics = Server.System<SharedPhysicsSystem>();
            foreach (var grid in new[] { hunter, prey.Grid })
            {
                physics.SetLinearVelocity(grid, Vector2.Zero);
                physics.SetAngularVelocity(grid, 0f);
            }

            transform.SetWorldPositionRotation(prey.Grid, transform.ToMapCoordinates(pose!.Coordinates).Position,
                transform.GetWorldRotation(hunter) + pose.Angle);
            var (ours, theirs, ourDock, theirDock) = pose.Docks[0];
            docking.Dock((ours, ourDock), (theirs, theirDock));
            Assert.That(docking.AreGridsDocked(Hunter().Grid, prey.Grid), Is.True);
            Assert.That(security.IsHostileDockingTarget(Hunter().Grid, Hunter().Group, prey.Grid), Is.False, "Its crew take their own prey for an intruder.");
        });
        await WaitUntilServer(() => Hunter().RaidEnds != null, 600, State);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter().Landed, Is.Null, $"Precondition: nobody has crossed. {State()}");
            // Sent over by hand if the bare deck had no post for him.
            var member = SEntMan.GetComponent<WGCrewComponent>(guard);
            if (Hunter().BoardingParty.TryAdd(guard, member.Post))
                Server.System<WGCrewSystem>().SetPost((guard, member), new EntityCoordinates(prey.Grid, new Vector2(1.5f, 0.5f)));

            TagNewbieShip(prey.Grid);
        });
        await WaitUntilServer(() => Hunter().Prey == null, 300, State);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter().RaidEnds, Is.Null, "The raid is over.");
            Assert.That(Hunter().BoardingParty, Is.Empty);
            Assert.That(SEntMan.GetComponent<WGCrewComponent>(guard).Post?.EntityId, Is.Not.EqualTo(prey.Grid), "The guard still has his post aboard.");
            var orders = Server.System<WGCrewObjectiveSystem>().Snapshot().Single(crew => crew.Group == Hunter().Group).Objectives;
            Assert.That(orders.Select(order => order.Kind), Does.Not.Contain(WGCrewObjectiveKind.Loot));
        });
        await EndNewbieScene(encounter, prey.Grid);
    }

    /// <summary>
    /// An abductor passes over a new player's ship, an admin can't order it at one, and it drops one that gets the tag on
    /// the way. Untagged, it picks the same ship.
    /// </summary>
    [Test]
    public async Task AbductorPassesOverANewbieShip()
    {
        var at = new Vector2(-9000f, -9000f);
        var (encounter, ship, abduct, cell) = await StartAbductor(at);
        EntityUid mark = default;
        string State() => RaiderState(encounter, ship, mark);
        await Server.WaitAssertion(() =>
        {
            mark = PutPlayerOnGrid(at + new Vector2(0f, 2000f));
            // The test body is bare, and an abductor wants someone living: the player takes a real one aboard.
            var body = SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(mark, new Vector2(0.5f)));
            // The deck is open to space, and he has to live through the whole test.
            Server.System<SharedGodmodeSystem>().EnableGodmode(body);
            Server.PlayerMan.SetAttachedEntity(ServerSession, body, force: true);
            TagNewbieShip(mark);
            abduct.NextMark = TimeSpan.Zero;
        });
        await RunTicks(300);
        await Server.WaitAssertion(() =>
        {
            Assert.That(abduct.Mark, Is.Null, $"It goes to take someone off a new player's ship. {State()}");
            Assert.That(abduct.Phase, Is.EqualTo(WGAbductPhase.Roam));
            var refusal = Server.System<WGEncounterSystem>().AdminOrder((encounter, SEntMan.GetComponent<WGEncounterComponent>(encounter)),
                "abductor", WGEncounterAdminOrder.Board, mark, null);
            Assert.That(refusal, Is.EqualTo(Server.ResolveDependency<ILocalizationManager>().GetString("wg-encounter-admin-order-newbie")));
            Assert.That(abduct.Mark, Is.Null);

            UntagNewbieShip(mark);
            abduct.NextMark = TimeSpan.Zero;
        });
        await WaitUntilServer(() => abduct.Mark == mark, 900, State);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ship.Boarded, Is.Null, "Precondition: it isn't aboard yet.");
            TagNewbieShip(mark);
        });
        await WaitUntilServer(() => abduct.Mark == null, 900, State);
        await Server.WaitAssertion(() =>
        {
            Assert.That(abduct.Phase, Is.EqualTo(WGAbductPhase.Roam), "Its mark gone, it roams.");

            // As it stands once docked, with its hands sent and none of them across yet.
            abduct.Mark = mark;
            abduct.Cell = cell;
            abduct.Phase = WGAbductPhase.Grab;
            abduct.PhaseSince = Server.Timing.CurTime;
            abduct.Spared.Clear();
        });
        await WaitUntilServer(() => abduct.Phase == WGAbductPhase.Roam, 300, State);
        await Server.WaitAssertion(() =>
        {
            Assert.That(abduct.Mark, Is.Null);
            Assert.That(abduct.Spared.ContainsKey(mark), Is.True, "The run at it ended there, not on a second try at docking.");
            Server.PlayerMan.SetAttachedEntity(ServerSession, SPlayer, force: true);
        });
        await EndNewbieScene(encounter, mark);
    }
}
