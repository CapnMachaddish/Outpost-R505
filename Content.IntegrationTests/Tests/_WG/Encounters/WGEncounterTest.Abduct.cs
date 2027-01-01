#nullable enable
using System.Collections.Generic;
using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.NPC.Components;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.Encounters;
using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Verbs;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>
/// Abductors: their crew take someone alive and hold them in a cell. A paid ransom or a run-out timer sends the prisoner
/// home with their cuffs off; a dead crew leaves the door open.
/// </summary>
public sealed partial class WGEncounterTest
{
    private const int AbductRansomAmount = 5000;

    /// <summary>A free deck tile on the Bastion, outside its cell: in through the engineering hatch.</summary>
    private static readonly Vector2 AbductorDeck = new(0.5f, -1.5f);

    [TestPrototypes]
    private const string AbductPrototypes = @"
- type: wgEncounter
  id: WGTestAbductor
  name: wg-encounter-name-convoy
  start: Manual
  lifetime: Persistent
  bounty:
    ship: abductor
    target: Crew
    spesos: 10000
    title: wg-bounty-title-abductor-light
    description: wg-bounty-desc-abductor-light
  ships:
  - key: abductor
    vessel: Bastion
    side: pirates
    profile: WGCrewProfileAbductor
    captain: false
    deckhands: 2
    guards: 0
    evades: false
    abduct:
      ransom: 5000
      markMin: 100000
      markMax: 100000
      holdTime: 100000
";

    /// <summary>Every hull an abductor can fly has a cell chair with a door to bolt.</summary>
    [Test]
    public async Task AbductorHullsHaveACell()
    {
        var protos = Server.ResolveDependency<IPrototypeManager>();
        var resources = Server.ResolveDependency<IResourceManager>();
        await Server.WaitAssertion(() =>
        {
            var checkedHulls = 0;
            foreach (var encounter in protos.EnumeratePrototypes<WGEncounterPrototype>())
            {
                foreach (var ship in encounter.Ships.Where(ship => ship.Abduct != null))
                {
                    var vessels = ship.Tiers.SelectMany(tier => tier.Vessels).Concat(ship.Vessels).ToList();
                    if (ship.Vessel is { } single)
                        vessels.Add(single);
                    Assert.That(vessels, Is.Not.Empty, $"{encounter.ID} flies nothing.");
                    foreach (var id in vessels)
                    {
                        var path = protos.Index<VesselPrototype>(id).ShuttlePath;
                        Assert.That(resources.ContentFileReadAllText(path).Contains("- proto: WGAbductCellChair"), Is.True,
                            $"{encounter.ID} flies {id}, which has no WGAbductCellChair.");
                        checkedHulls++;
                    }
                }
            }

            Assert.That(checkedHulls, Is.GreaterThan(0));
        });
    }

    /// <summary>A scene: a real abductor with a free tile for the test player on its own deck.</summary>
    private async Task<(EntityUid Encounter, WGEncounterShipState Ship, WGAbductState Abduct, EntityUid Cell)> StartAbductor(Vector2 at,
        string prototype = "WGTestAbductor")
    {
        EntityUid encounter = default;
        WGEncounterShipState ship = default!;
        EntityUid cell = default;
        await Server.WaitAssertion(() =>
        {
            var proto = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(prototype);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(proto, new MapCoordinates(at, MapData.MapId), out encounter), Is.True);
            ship = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["abductor"];
        });

        await WaitUntilServer(() => !ship.Building && !ship.Virtual, 600);
        await Server.WaitAssertion(() =>
        {
            var found = Server.System<WGAbductCellSystem>().FindCell(ship.Grid);
            Assert.That(found, Is.Not.Null, "The hull has a cell.");
            cell = found!.Value;
            Assert.That(ship.Abduct, Is.Not.Null);
        });

        return (encounter, ship, ship.Abduct!, cell);
    }

    /// <summary>Crew stun, cuff and drag a mob to the chair across the hull, door included, and it stays alive.</summary>
    [Test]
    public async Task GrabbersStunCuffAndStrapSomeoneIn()
    {
        var (_, ship, _, cell) = await StartAbductor(new Vector2(3000f, 3000f));
        EntityUid captive = default;
        await Server.WaitAssertion(() =>
        {
            // Outside the cell; the player stands aboard too, or the crew's AI stays asleep.
            captive = SEntMan.SpawnAttachedTo("MobHuman", Transform(ship.Grid, AbductorDeck));
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, Transform(ship.Grid, AbductorDeck));
            var grabbers = Server.System<WGCrewGrabberSystem>();
            var crew = SEntMan.EntityQueryEnumerator<WGCrewComponent>();
            var sent = 0;
            while (crew.MoveNext(out var uid, out var member))
            {
                if (member.Group != ship.Group || member.Role != "WGCrewDeckhand")
                    continue;
                grabbers.Order(uid, captive, cell);
                sent++;
            }

            Assert.That(sent, Is.GreaterThan(0), "There are hands to send.");
        });

        var taken = false;
        for (var i = 0; i < 60 && !taken; i++)
        {
            await RunTicks(100);
            await Server.WaitPost(() => taken = SEntMan.TryGetComponent<BuckleComponent>(captive, out var buckle) && buckle.BuckledTo == cell);
        }

        await Server.WaitAssertion(() =>
        {
            var state = new System.Text.StringBuilder();
            var xform = SEntMan.GetComponent<TransformComponent>(captive);
            state.Append($"captive at {xform.Coordinates}, cuffed {SEntMan.GetComponent<CuffableComponent>(captive).CuffedHandCount}, ");
            var stamina = SEntMan.GetComponent<StaminaComponent>(captive);
            state.Append($"stamina crit {stamina.Critical} dmg {stamina.StaminaDamage} of {stamina.CritThreshold}, hands {SEntMan.GetComponentOrNull<Content.Shared.Hands.Components.HandsComponent>(captive)?.Count}, ");
            state.Append($"puller {SEntMan.GetComponent<Content.Shared.Movement.Pulling.Components.PullableComponent>(captive).Puller}, ");
            state.Append($"cell at {SEntMan.GetComponent<TransformComponent>(cell).Coordinates}");
            var crew = SEntMan.EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
            while (crew.MoveNext(out var uid, out var member, out var at))
            {
                if (member.Group != ship.Group)
                    continue;
                var grabber = SEntMan.TryGetComponent<WGCrewGrabberComponent>(uid, out var job);
                state.Append($"; crew {member.Role} at {at.Coordinates} grabbing {grabber} swings {job?.Swings}");
                var hands = Server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
                state.Append($" holds [{string.Join(",", hands.EnumerateHeld(uid).Select(item => SEntMan.ToPrettyString(item).ToString()))}]");
                var inventory = Server.System<Content.Shared.Inventory.InventorySystem>();
                foreach (var slot in new[] { "belt", "pocket1", "pocket2" })
                {
                    if (inventory.TryGetSlotEntity(uid, slot, out var worn))
                        state.Append($" {slot}={SEntMan.ToPrettyString(worn.Value)}");
                }
            }

            Assert.That(taken, Is.True, state.ToString());
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CuffableComponent>(captive).CuffedHandCount, Is.GreaterThan(0), "Cuffed.");
            Assert.That(SEntMan.GetComponent<MobStateComponent>(captive).CurrentState, Is.EqualTo(Content.Shared.Mobs.MobState.Alive), "Taken alive.");
            Assert.That(SEntMan.GetComponent<Content.Shared.Damage.DamageableComponent>(captive).TotalDamage.Float(), Is.LessThan(1f), "Taken unhurt.");
        });
    }

    /// <summary>
    /// A ransom paid over the hail leaves the prisoner free aboard, the crew standing down and the doors unlocked, and
    /// the ship waits till they are off it. The scanner shows a hostage until then.
    /// </summary>
    [Test]
    public async Task HailPaidRansomHoldsTheShipForCollection()
    {
        var (encounter, ship, abduct, cell) = await StartAbductor(new Vector2(-9000f, 9000f));
        var mob = default(EntityUid);
        await Server.WaitAssertion(() =>
        {
            mob = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(cell).Coordinates);
            SEntMan.EnsureComponent<BankAccountComponent>(SPlayer);
            var bank = Server.System<BankSystem>();
            bank.TryGetBalance(SPlayer, out var balance);
            if (balance < AbductRansomAmount * 2)
                bank.TryBankDeposit(SPlayer, AbductRansomAmount * 2 - balance, false);

            Assert.That(Server.System<Content.Shared.Buckle.SharedBuckleSystem>().TryBuckle(mob, mob, cell, popup: false), Is.True);
            abduct.Prisoner = mob;
            abduct.Cell = cell;
            abduct.Phase = WGAbductPhase.Grab;
            abduct.PhaseSince = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
        });

        await WaitUntilServer(() => abduct.Phase == WGAbductPhase.Ransom, 200);
        await Server.WaitAssertion(() =>
        {
            var shuttles = Server.System<Content.Shared.Shuttles.Systems.SharedShuttleSystem>();
            Assert.That(shuttles.GetIFFLabel(ship.Grid), Does.Contain("HOSTAGE"), "The scanner says so.");

            var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
            Assert.That(Server.System<WGEncounterSystem>().AbductPayRansom((encounter, comp), ship, abduct, SPlayer, handover: true), Is.True);
            Assert.That(abduct.Phase, Is.EqualTo(WGAbductPhase.Handover));
            Assert.That(SEntMan.GetComponent<BuckleComponent>(mob).BuckledTo, Is.Null, "Out of the chair.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(mob).GridUid, Is.EqualTo(ship.Grid), "Still aboard, not sent home.");

            var crew = SEntMan.EntityQueryEnumerator<WGCrewComponent>();
            while (crew.MoveNext(out var uid, out var member))
            {
                if (member.Group == ship.Group)
                    Assert.That(Server.System<WGCrewSystem>().GetEngagement(uid), Is.EqualTo(Content.Server._WG.Numob.MobEngagement.Never), "The crew stand down.");
            }

            Assert.That(abduct.Unlocked, Is.Not.Empty, "The doors are unlocked.");
        });

        await RunTicks(120);
        await Server.WaitAssertion(() =>
        {
            Assert.That(abduct.Phase, Is.EqualTo(WGAbductPhase.Handover), "It waits while they are aboard.");
            Server.System<SharedTransformSystem>().SetCoordinates(mob, new EntityCoordinates(MapData.MapUid, new Vector2(-9000f, 9500f)));
            abduct.HandoverEnds = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
        });

        await WaitUntilServer(() => abduct.Phase == WGAbductPhase.Roam, 300);
        await Server.WaitAssertion(() =>
        {
            var shuttles = Server.System<Content.Shared.Shuttles.Systems.SharedShuttleSystem>();
            Assert.That(shuttles.GetIFFLabel(ship.Grid) ?? string.Empty, Does.Not.Contain("HOSTAGE"));
            Assert.That(abduct.Unlocked, Is.Empty);
            Assert.That(abduct.Truce, Is.Empty);
            var crew = SEntMan.EntityQueryEnumerator<WGCrewComponent>();
            while (crew.MoveNext(out var uid, out var member))
            {
                if (member.Group == ship.Group)
                    Assert.That(Server.System<WGCrewSystem>().GetEngagement(uid), Is.Not.EqualTo(Content.Server._WG.Numob.MobEngagement.Never));
            }
        });
    }

    /// <summary>A crew flagged to spare crewed ships holds fire on a ship with a player aboard, and on one docked to it.</summary>
    [Test]
    public async Task CrewSparingCrewedShipsHoldsFireOnThem()
    {
        EntityUid judge = default, player = default, reaver = default;
        await Server.WaitAssertion(() =>
        {
            var spawner = Server.System<Content.Server._WG.Administration.Systems.AdminVesselSpawnSystem>();
            var vessel = Server.ResolveDependency<IPrototypeManager>().Index<VesselPrototype>("Bastion");
            Assert.That(spawner.TrySpawnVessel(vessel, MapData.MapId, new Vector2(30000f, 30000f), null, out var first), Is.True);
            Assert.That(spawner.TrySpawnVessel(vessel, MapData.MapId, new Vector2(30200f, 30000f), null, out var second), Is.True);
            Assert.That(spawner.TrySpawnVessel(vessel, MapData.MapId, new Vector2(30400f, 30000f), null, out var third), Is.True);
            judge = first!.Value;
            player = second!.Value;
            reaver = third!.Value;
            SEntMan.EnsureComponent<WGCrewShipProfileComponent>(judge).Profile = "WGCrewProfileJudge";
            SEntMan.EnsureComponent<WGCrewShipProfileComponent>(reaver).Profile = "WGCrewProfileAbductor";

            var spared = Server.System<WGCrewSparedSystem>();
            Assert.That(spared.HoldsFireOn(judge, player), Is.False, "Nobody aboard.");
            Assert.That(spared.HoldsFireOn(reaver, player), Is.False, "Only a flagged crew holds fire.");

            var docking = Server.System<Content.Server.Shuttles.Systems.DockingSystem>();
            docking.Dock(docking.GetDocks(reaver)[0], docking.GetDocks(player)[0]);
            Assert.That(spared.HoldsFireOn(judge, reaver), Is.False, "Docked to an empty ship.");
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, Transform(player, AbductorDeck));
        });

        await RunTicks(2);
        await Server.WaitAssertion(() =>
        {
            var spared = Server.System<WGCrewSparedSystem>();
            Assert.That(spared.HoldsFireOn(judge, player), Is.True, "A player aboard.");
            Assert.That(spared.HoldsFireOn(judge, reaver), Is.True, "Docked to a ship with a player aboard.");
            Assert.That(spared.HoldsFireOn(reaver, player), Is.False, "Only a flagged crew holds fire.");
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, new EntityCoordinates(MapData.MapUid, Vector2.Zero));
        });
    }

    /// <summary>A baton all but flat is full and switched on again after a swing in an abductor's hands.</summary>
    [Test]
    public async Task AbductorBatonsNeverRunFlat()
    {
        var (_, ship, _, _) = await StartAbductor(new Vector2(9000f, -9000f));
        await Server.WaitAssertion(() =>
        {
            EntityUid mob = default;
            var crew = SEntMan.EntityQueryEnumerator<WGCrewComponent, WGCrewNonLethalComponent>();
            while (crew.MoveNext(out var uid, out var member, out _))
            {
                if (member.Group == ship.Group)
                    mob = uid;
            }

            Assert.That(mob.IsValid(), Is.True, "The crew are non-lethal.");
            var baton = SEntMan.SpawnAttachedTo("WGCrewAbductorBaton", SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            var battery = SEntMan.GetComponent<Content.Shared.Power.Components.BatteryComponent>(baton);
            Server.System<Content.Server.Power.EntitySystems.BatterySystem>().SetCharge(baton, 1f, battery);
            var toggle = Server.System<Content.Shared.Item.ItemToggle.ItemToggleSystem>();
            Assert.That(toggle.IsActivated(baton), Is.False, "Too flat to stay on.");

            var swing = new Content.Shared.Weapons.Melee.Events.MeleeAttackEvent(baton);
            SEntMan.EventBus.RaiseLocalEvent(mob, ref swing);
            Assert.That(battery.CurrentCharge, Is.EqualTo(battery.MaxCharge));
            Assert.That(toggle.IsActivated(baton), Is.True);
        });
    }

    /// <summary>An admin's board order drops what the abductor was flying, and its crew fly to the ship and dock with it.</summary>
    [Test]
    public async Task AdminBoardOrderFliesAnAbductorToTheShip()
    {
        var (encounter, ship, abduct, cell) = await StartAbductor(new Vector2(9000f, 9000f));
        EntityUid mark = default;
        EntityUid body = default;
        await Server.WaitAssertion(() =>
        {
            var vessel = Server.ResolveDependency<IPrototypeManager>().Index<VesselPrototype>("Bastion");
            Assert.That(Server.System<Content.Server._WG.Administration.Systems.AdminVesselSpawnSystem>()
                .TrySpawnVessel(vessel, MapData.MapId, new Vector2(9000f, 9300f), null, out var grid), Is.True);
            mark = grid!.Value;

            // Docking tries to open each port once. Keep both ships' airlocks powered through the boarding.
            var power = Server.System<Content.Server.Power.EntitySystems.PowerReceiverSystem>();
            var airlocks = SEntMan.EntityQueryEnumerator<AirlockComponent, TransformComponent>();
            while (airlocks.MoveNext(out var door, out _, out var xform))
            {
                if (xform.GridUid == ship.Grid || xform.GridUid == mark)
                    power.SetNeedsPower(door, false);
            }

            var encounters = Server.System<WGEncounterSystem>();
            var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
            Assert.That(encounters.AdminOrder((encounter, comp), "abductor", WGEncounterAdminOrder.Board, mark, null), Is.Not.Null,
                "Nobody is aboard to take.");
            Assert.That(abduct.Mark, Is.Null);

            // Nobody can cuff an AI in its core, so it doesn't count.
            var players = Server.ResolveDependency<Robust.Server.Player.IPlayerManager>();
            var core = SEntMan.SpawnAttachedTo("PlayerStationAiVessel", Transform(mark, AbductorDeck));
            Assert.That(Server.System<Content.Shared.Silicons.StationAi.SharedStationAiSystem>()
                .TryGetHeld(new Entity<Content.Shared.Silicons.StationAi.StationAiCoreComponent?>(core, null), out var ai), Is.True);
            players.SetAttachedEntity(ServerSession, ai, force: true);
            Assert.That(encounters.AdminOrder((encounter, comp), "abductor", WGEncounterAdminOrder.Board, mark, null), Is.Not.Null,
                "An abductor goes for a ship with only an AI aboard.");

            // The test body is bare: the player takes a real one aboard.
            body = SEntMan.SpawnAttachedTo("MobHuman", Transform(mark, AbductorDeck));
            players.SetAttachedEntity(ServerSession, body, force: true);
            SEntMan.DeleteEntity(core);
            Assert.That(encounters.AdminOrder((encounter, comp), "abductor", WGEncounterAdminOrder.Board, mark, null), Is.Null);
            Assert.That(abduct.Mark, Is.EqualTo(mark));
            Assert.That(abduct.Phase, Is.EqualTo(WGAbductPhase.Close).Or.EqualTo(WGAbductPhase.Dock));
        });

        await Until(() => abduct.Phase != WGAbductPhase.Close && abduct.Phase != WGAbductPhase.Dock, 240, "The abductor docks with the ship it was sent at.");
        await Server.WaitAssertion(() => Assert.That(ship.Boarded, Is.EqualTo(mark)));
        // Checked as the ransom starts: Ransom begins with them in the chair, and a prisoner may then get out of it in
        // the cell and stew there, so a look up to 10 s later sometimes found the chair empty.
        var story = new System.Text.StringBuilder();
        for (var i = 0; i < 400 && abduct.Phase != WGAbductPhase.Ransom; i++)
        {
            await RunTicks(30);
            if (i % 20 != 19 || abduct.Phase == WGAbductPhase.Ransom)
                continue;

            await Server.WaitPost(() =>
            {
                var at = SEntMan.GetComponent<TransformComponent>(body);
                story.Append($"\n{(i + 1) / 2}s {abduct.Phase} body on {at.GridUid} {at.LocalPosition} cuffs {SEntMan.GetComponent<CuffableComponent>(body).CuffedHandCount} ");
                story.Append($"stamina {SEntMan.GetComponent<StaminaComponent>(body).StaminaDamage} puller {SEntMan.GetComponent<Content.Shared.Movement.Pulling.Components.PullableComponent>(body).Puller}");
                var docking = Server.System<Content.Server.Shuttles.Systems.DockingSystem>();
                foreach (var dock in docking.GetDocks(ship.Grid).Concat(docking.GetDocks(mark)))
                {
                    var door = SEntMan.GetComponent<DoorComponent>(dock.Owner);
                    story.Append($" | dock {dock.Owner} {door.State} powered {SEntMan.GetComponent<AirlockComponent>(dock.Owner).Powered}");
                }
                var crew = SEntMan.EntityQueryEnumerator<WGCrewGrabberComponent, TransformComponent>();
                while (crew.MoveNext(out var uid, out var job, out var where))
                {
                    story.Append($" | {uid} on {where.GridUid} {where.LocalPosition} swings {job.Swings} {DescribeWalk(uid)}");
                }
            });
        }

        Assert.That(abduct.Phase, Is.EqualTo(WGAbductPhase.Ransom), $"Its hands take the player across the port and into the chair.{story}");
        await Server.WaitAssertion(() =>
        {
            Assert.That(abduct.Prisoner, Is.EqualTo(body));
            Assert.That(SEntMan.GetComponent<BuckleComponent>(body).BuckledTo, Is.EqualTo(cell));
            Assert.That(SEntMan.GetComponent<TransformComponent>(body).GridUid, Is.EqualTo(ship.Grid));
            Assert.That(SEntMan.GetComponent<MobStateComponent>(body).CurrentState, Is.EqualTo(Content.Shared.Mobs.MobState.Alive));
        });
    }

    /// <summary>An AI counts towards the most players a mark may have aboard, though nobody can cuff it.</summary>
    [Test]
    public async Task AbductorCountsAnAiAsCrew()
    {
        var at = new Vector2(15000f, -15000f);
        var (encounter, ship, abduct, _) = await StartAbductor(at);
        var others = await Server.AddDummySessions(2);
        EntityUid mark = default;
        var crew = new List<EntityUid>();
        string State() => RaiderState(encounter, ship, mark);

        void AssertAboard()
        {
            foreach (var uid in crew)
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(uid).GridUid, Is.EqualTo(mark), $"Precondition: {SEntMan.ToPrettyString(uid)} is aboard.");
            }
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(ship.Abduct!.Config.MaxCrew, Is.EqualTo(2), "Precondition: three players are one too many.");
            mark = PutPlayerOnGrid(at + new Vector2(0f, 2000f));
            // Each stands two tiles from the next: on one tile the core pushes the people off the ship.
            for (var x = 1; x <= 6; x++)
            {
                Server.System<SharedMapSystem>().SetTile(mark, SEntMan.GetComponent<MapGridComponent>(mark), new Vector2i(x, 0), new Tile(1));
            }

            // The deck is open to space, and they have to live through the whole test.
            foreach (var (player, x) in new[] { (ServerSession, 2.5f), (others[0], 4.5f) })
            {
                var body = SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(mark, new Vector2(x, 0.5f)));
                crew.Add(body);
                Server.System<Content.Shared.Damage.Systems.SharedGodmodeSystem>().EnableGodmode(body);
                Server.PlayerMan.SetAttachedEntity(player, body, force: true);
            }

            var core = SEntMan.SpawnAttachedTo("PlayerStationAiVessel", new EntityCoordinates(mark, new Vector2(6.5f, 0.5f)));
            Assert.That(Server.System<Content.Shared.Silicons.StationAi.SharedStationAiSystem>()
                .TryGetHeld(new Entity<Content.Shared.Silicons.StationAi.StationAiCoreComponent?>(core, null), out var ai), Is.True);
            crew.Add(ai);
            Server.PlayerMan.SetAttachedEntity(others[1], ai, force: true);
            abduct.NextMark = TimeSpan.Zero;
        });
        await RunTicks(300);
        await Server.WaitAssertion(() =>
        {
            AssertAboard();
            Assert.That(abduct.NextMark, Is.GreaterThan(TimeSpan.Zero), "Precondition: it has looked for a mark.");
            Assert.That(abduct.Mark, Is.Null, $"It goes after a ship with more players than it takes on. {State()}");

            Server.PlayerMan.SetAttachedEntity(others[0], null);
            abduct.NextMark = TimeSpan.Zero;
        });
        await WaitUntilServer(() => abduct.Mark == mark, 900, State);
        await EndNewbieScene(encounter, mark);
        await Server.RemoveAllDummySessions();
    }

    /// <summary>Show where a crew member was trying to walk and what was touching them.</summary>
    private string DescribeWalk(EntityUid mob)
    {
        var steering = SEntMan.GetComponentOrNull<NPCSteeringComponent>(mob);
        var contacts = Server.System<SharedPhysicsSystem>().GetContactingEntities(mob)
            .Select(uid => SEntMan.ToPrettyString(uid));
        return $"steering {steering?.Status} to {steering?.Coordinates}, direct {steering?.DirectMove}, "
            + $"path {steering?.CurrentPath.Count}, contacts [{string.Join(", ", contacts)}]";
    }

    /// <summary>The prisoner buys their way out from the chair, and goes home uncuffed with the money gone.</summary>
    [Test]
    public async Task PaidRansomSendsThePrisonerHome()
    {
        var (encounter, ship, abduct, cell) = await StartAbductor(new Vector2(-3000f, 3000f));
        EntityUid home = default;
        await Server.WaitAssertion(() =>
        {
            var mapSystem = Server.System<SharedMapSystem>();
            var grid = mapSystem.CreateGridEntity(MapData.MapId);
            home = grid.Owner;
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 5; x++)
            for (var y = 0; y < 5; y++)
                tiles.Add((new Vector2i(x, y), new Tile(1)));
            mapSystem.SetTiles(grid, tiles);
            Server.System<SharedTransformSystem>().SetCoordinates(home, new EntityCoordinates(MapData.MapUid, new Vector2(-3000f, 3100f)));

            SEntMan.EnsureComponent<BankAccountComponent>(SPlayer);
            var bank = Server.System<BankSystem>();
            bank.TryGetBalance(SPlayer, out var balance);
            if (balance < AbductRansomAmount * 2)
                bank.TryBankDeposit(SPlayer, AbductRansomAmount * 2 - balance, false);

            // The test body is bare: it is given what a real prisoner's has.
            SEntMan.EnsureComponent<BuckleComponent>(SPlayer);
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, SEntMan.GetComponent<TransformComponent>(cell).Coordinates);
            Assert.That(Server.System<Content.Shared.Buckle.SharedBuckleSystem>().TryBuckle(SPlayer, SPlayer, cell, popup: false), Is.True);
            abduct.Mark = home;
            abduct.Prisoner = SPlayer;
            abduct.Cell = cell;
            abduct.RansomEnds = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime + TimeSpan.FromHours(1);
            abduct.Phase = WGAbductPhase.Ransom;
            Server.System<WGAbductCellSystem>().Hold((cell, SEntMan.GetComponent<WGAbductCellComponent>(cell)), SPlayer, AbductRansomAmount);
        });

        await Server.WaitAssertion(() =>
        {
            var verbs = Server.System<SharedVerbSystem>().GetLocalVerbs(cell, SPlayer, typeof(AlternativeVerb));
            var pay = verbs.SingleOrDefault(verb => verb.Text.Contains("5,000") || verb.Text.Contains("5000"));
            Assert.That(pay, Is.Not.Null, "The prisoner is offered the ransom from the chair.");
            var bank = Server.System<BankSystem>();
            bank.TryGetBalance(SPlayer, out var before);
            pay!.Act!();
            bank.TryGetBalance(SPlayer, out var after);
            Assert.That(before - after, Is.EqualTo(AbductRansomAmount), "The ransom came out of their account.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(SPlayer).GridUid, Is.EqualTo(home), "Sent home.");
            Assert.That(SEntMan.GetComponent<BuckleComponent>(SPlayer).BuckledTo, Is.Null, "Out of the chair.");
            Assert.That(abduct.Phase, Is.EqualTo(WGAbductPhase.Roam), "The ship roams again.");
            Assert.That(abduct.Spared.ContainsKey(home), Is.True, "It leaves that ship alone a while.");
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, new EntityCoordinates(MapData.MapUid, Vector2.Zero));
        });
    }

    /// <summary>
    /// From hands on someone to the ransom: the prisoner in the chair raises the warrant and bolts the door behind the
    /// crew, and with nobody paying they are sent home cuffs off when the ship's patience runs out.
    /// </summary>
    [Test]
    public async Task UnpaidPrisonerIsHeldThenSentHome()
    {
        await Server.WaitPost(() => EnsureBoard());
        var (encounter, ship, abduct, cell) = await StartAbductor(new Vector2(-3000f, -3000f));
        EntityUid captive = default;
        EntityUid home = default;
        await Server.WaitAssertion(() =>
        {
            var mapSystem = Server.System<SharedMapSystem>();
            var grid = mapSystem.CreateGridEntity(MapData.MapId);
            home = grid.Owner;
            var deck = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 5; x++)
            for (var y = 0; y < 5; y++)
                deck.Add((new Vector2i(x, y), new Tile(1)));
            mapSystem.SetTiles(grid, deck);
            Server.System<SharedTransformSystem>().SetCoordinates(home, new EntityCoordinates(MapData.MapUid, new Vector2(-3000f, -2900f)));

            captive = SEntMan.SpawnAttachedTo("MobHuman", Transform(ship.Grid, AbductorDeck));
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, Transform(ship.Grid, AbductorDeck));
            abduct.Mark = home;
            abduct.Prisoner = captive;
            abduct.Cell = cell;
            abduct.Phase = WGAbductPhase.Grab;
            abduct.PhaseSince = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
        });

        await WaitUntilServer(() => abduct.Phase == WGAbductPhase.Ransom, 6000);
        await Server.WaitAssertion(() =>
        {
            Assert.That(abduct.Taken, Is.EqualTo(1));
            Assert.That(abduct.RansomEnds, Is.Not.Null);
            Assert.That(Server.System<WGEncounterBountySystem>().Pool(encounter), Is.EqualTo(15000), "The ransom goes on the warrant.");
            Assert.That(SEntMan.GetComponent<WGAbductCellComponent>(cell).Prisoner, Is.EqualTo(captive));
        });

        // The hands walk out and the door is shut and bolted behind them.
        var lookup = Server.System<EntityLookupSystem>();
        bool Sealed()
        {
            var doors = new HashSet<Entity<AirlockComponent>>();
            lookup.GetEntitiesInRange(SEntMan.GetComponent<TransformComponent>(cell).Coordinates, 2.5f, doors);
            return doors.Count > 0 && doors.All(door => SEntMan.GetComponent<DoorComponent>(door).State == DoorState.Closed
                                                        && SEntMan.GetComponent<DoorBoltComponent>(door).BoltsDown);
        }

        // This wait flakes on CI with no clue why, so a miss reports what kept the door from sealing.
        var sealedUp = false;
        for (var waited = 0; waited < 3000 && !sealedUp; waited += 20)
        {
            await RunTicks(20);
            await Server.WaitPost(() => sealedUp = Sealed());
        }

        await Server.WaitAssertion(() =>
        {
            if (sealedUp)
                return;

            var at = SEntMan.GetComponent<TransformComponent>(cell).Coordinates;
            var story = new System.Text.StringBuilder($"phase {abduct.Phase}, prisoner buckled to {SEntMan.GetComponent<BuckleComponent>(captive).BuckledTo}");
            var doors = new HashSet<Entity<AirlockComponent>>();
            lookup.GetEntitiesInRange(at, 2.5f, doors);
            foreach (var door in doors)
            {
                var powered = SEntMan.GetComponentOrNull<Content.Server.Power.Components.ApcPowerReceiverComponent>(door)?.Powered;
                story.Append($"; door {SEntMan.GetComponent<DoorComponent>(door).State}, bolted {SEntMan.GetComponent<DoorBoltComponent>(door).BoltsDown}, powered {powered}");
            }

            var crew = new HashSet<Entity<WGCrewComponent>>();
            lookup.GetEntitiesInRange(at, 2.5f, crew);
            foreach (var hand in crew)
                story.Append($"; crewman {SEntMan.ToPrettyString(hand)} at {SEntMan.GetComponent<TransformComponent>(hand).LocalPosition}, duty {hand.Comp.Duty}, post {hand.Comp.Post}, grabbing {SEntMan.HasComponent<WGCrewGrabberComponent>(hand)}");

            Assert.Fail($"The cell was never sealed: {story}");
        });

        // Looked at in the chair: the test's bare home grid has no air, so a few ticks there hurt on their own.
        await Server.WaitAssertion(() =>
        {
            var hurt = SEntMan.GetComponent<Content.Shared.Damage.DamageableComponent>(captive).Damage.DamageDict
                .Where(pair => pair.Value > 0).Select(pair => $"{pair.Key}={pair.Value}");
            Assert.That(hurt, Is.Empty, "Held unhurt, with nobody beating them in the chair.");
        });

        await Server.WaitPost(() => abduct.RansomEnds = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime);
        await WaitUntilServer(() => abduct.Phase == WGAbductPhase.Roam, 300);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(captive).GridUid, Is.EqualTo(home), "Sent home.");
            Assert.That(SEntMan.GetComponent<CuffableComponent>(captive).CuffedHandCount, Is.Zero, "Cuffs off.");
            Assert.That(SEntMan.GetComponent<BuckleComponent>(captive).BuckledTo, Is.Null);
            var damage = SEntMan.GetComponent<Content.Shared.Damage.DamageableComponent>(captive).Damage.DamageDict
                .Where(pair => pair.Value > 0).Select(pair => $"{pair.Key}={pair.Value}");
            Assert.That(SEntMan.GetComponent<MobStateComponent>(captive).CurrentState, Is.EqualTo(Content.Shared.Mobs.MobState.Alive),
                string.Join(", ", damage));
            Assert.That(abduct.Spared.ContainsKey(home), Is.True);
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, new EntityCoordinates(MapData.MapUid, Vector2.Zero));
        });
    }

    /// <summary>With the crew dead the door stands open for a rescue, and the prisoner isn't deleted with the hull.</summary>
    [Test]
    public async Task DeadCrewLeaveTheCellDoorOpen()
    {
        var (encounter, ship, abduct, cell) = await StartAbductor(new Vector2(3000f, -3000f));
        await Server.WaitAssertion(() =>
        {
            abduct.Cell = cell;
            abduct.Prisoner = SPlayer;
            abduct.RansomEnds = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime + TimeSpan.FromHours(1);
            abduct.Phase = WGAbductPhase.Ransom;
            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, SEntMan.GetComponent<TransformComponent>(cell).Coordinates);

            var crew = SEntMan.EntityQueryEnumerator<WGCrewComponent, MobStateComponent>();
            var mobs = Server.System<Content.Shared.Mobs.Systems.MobStateSystem>();
            while (crew.MoveNext(out var uid, out var member, out var state))
            {
                if (member.Group == ship.Group)
                    mobs.ChangeMobState(uid, Content.Shared.Mobs.MobState.Dead, state);
            }
        });

        await WaitUntilServer(() => abduct.Prisoner == null, 600);
        await Server.WaitAssertion(() =>
        {
            var lookup = Server.System<EntityLookupSystem>();
            var doors = new HashSet<Entity<AirlockComponent>>();
            lookup.GetEntitiesInRange(SEntMan.GetComponent<TransformComponent>(cell).Coordinates, 2.5f, doors);
            Assert.That(doors, Is.Not.Empty, "The cell has a door.");
            foreach (var door in doors)
            {
                Assert.That(SEntMan.GetComponent<DoorComponent>(door).State, Is.Not.EqualTo(DoorState.Closed), "Left open for a rescue.");
            }

            Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, new EntityCoordinates(MapData.MapUid, Vector2.Zero));
        });
    }

    private new EntityCoordinates Transform(EntityUid parent, Vector2 offset)
    {
        return new EntityCoordinates(parent, offset);
    }
}
