#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.ShipTactics;
using Content.Server.NPC.HTN;
using Content.Server.Shuttles.Components;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>Ships shot at from past their own guns close or get clear, and a pack sends one of its own after the shooter.</summary>
public sealed partial class WGEncounterTest
{
    private static ProtoId<WGEncounterPrototype> WGTestHuntProto => "WGTestHunt";

    [TestPrototypes]
    private const string RangePrototypes = @"
- type: wgEncounter
  id: WGTestHunt
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: one
    vessel: WGDredger
    side: raiders
    skill: Regular
    playerTargetsOnly: true
    traits: [ WGTestDoctrineLone ]
  - key: two
    vessel: WGDredger
    offset: 200, 0
    side: raiders
    skill: Regular
    playerTargetsOnly: true
    traits: [ WGTestDoctrineLone ]
  - key: three
    vessel: WGDredger
    offset: 400, 0
    side: raiders
    skill: Regular
    playerTargetsOnly: true
    traits: [ WGTestDoctrineLone ]
";

    /// <summary>A lone ship under fire it can't answer goes for the shooter at its best speed, and gets out of range when it isn't gaining.</summary>
    [Test]
    public async Task AnOutrangedShipClosesThenBreaksOff()
    {
        EntityUid encounter = default, prey = default;
        var tactics = Server.System<WGShipTacticsSystem>();
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestLoneProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-31000, -33000), MapData.MapId), out encounter), Is.True);
        });
        await RunTicks(120);
        var one = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["one"].Grid;
        await Server.WaitAssertion(() =>
        {
            Server.System<WGEncounterSystem>().SetOrders(encounter, "one", new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Hold } });
            prey = SpawnPrey(Server.System<SharedTransformSystem>().GetWorldPosition(one) + new Vector2(0f, 3000f));
            Hit(one, prey);
        });
        await WaitUntilServer(() => tactics.FocusOf(one) == prey, 600);
        // The ship can't tell it is outranged until a gunner has reached the console and measured its guns.
        await WaitUntilServer(() => GunsMeasured(one), 900, () => Describe(one));
        await Server.WaitAssertion(() =>
        {
            var now = Server.ResolveDependency<IGameTiming>().CurTime;
            void Step(int seconds)
            {
                for (var i = 0; i < seconds; i++)
                    tactics.Plan(now += TimeSpan.FromSeconds(1));
            }

            WGPilotDutyComponent Pilot() => SEntMan.EntityQuery<WGPilotDutyComponent>().Single(duty => duty.FocusTarget == prey);

            Step(2);
            Assert.That(tactics.StanceOf(one), Is.Not.EqualTo(WGTacticStance.Withdraw));
            Assert.That(Pilot().AttackSpeed, Is.GreaterThanOrEqualTo(MathF.Round(SEntMan.GetComponent<ShuttleComponent>(one).BaseMaxLinearVelocity)),
                "It makes for the shooter at the best speed its hull has.");
            Step(60);
            Assert.That(tactics.StanceOf(one), Is.EqualTo(WGTacticStance.Withdraw), "No nearer for all that time, it breaks off.");
            Assert.That(Pilot().AttackRadius, Is.GreaterThan(3000f), "Out past where it was being hit.");
            Step(80);
            Assert.That(tactics.StanceOf(one), Is.Not.EqualTo(WGTacticStance.Withdraw), "But not for ever.");
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(prey);
        });
        await RunTicks(10);
    }

    /// <summary>A crewman who takes the helm over from a pilot away from it, or gone, goes on with the fight the ship is in.</summary>
    [Test]
    public async Task ARelievedPilotsShipFightsOn([Values] bool gone)
    {
        EntityUid encounter = default, prey = default, pilot = default;
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestLoneProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-31000, -33000), MapData.MapId), out encounter), Is.True);
        });
        await RunTicks(120);
        var one = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["one"].Grid;
        await Server.WaitAssertion(() =>
        {
            Server.System<WGEncounterSystem>().SetOrders(encounter, "one", new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Hold } });
            pilot = PilotOf(one)!.Value;
            prey = SpawnPrey(Server.System<SharedTransformSystem>().GetWorldPosition(one) + new Vector2(0f, 3000f));
            Hit(one, prey);
            Assert.That(SEntMan.GetComponent<WGPilotDutyComponent>(pilot).LoiterCenter?.EntityId, Is.EqualTo(prey), "The first pilot didn't answer the attack.");

            if (gone)
            {
                SEntMan.DeleteEntity(pilot);
                return;
            }

            // Alive and aboard, but he never goes back to the helm.
            Server.System<HTNSystem>().SetHTNEnabled((pilot, SEntMan.GetComponent<HTNComponent>(pilot)), false);
            Server.System<WGPilotDutySystem>().ReleaseHelm(pilot);
        });

        await WaitUntilServer(() => PilotOf(one) is { } heir && heir != pilot, 600, () => Describe(one));
        await Server.WaitAssertion(() =>
        {
            var duty = SEntMan.GetComponent<WGPilotDutyComponent>(PilotOf(one)!.Value);
            Assert.That(duty.ResumeOrder ?? duty.Orders, Is.EqualTo(WGPilotOrder.Loiter), "The new pilot holds still under fire.");
            Assert.That(duty.OrbitKind, Is.EqualTo(WGCrewObjectiveKind.Attack));
            Assert.That(duty.LoiterCenter?.EntityId, Is.EqualTo(prey), "The new pilot isn't after the attacker.");
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(prey);
        });
        await RunTicks(10);
    }

    /// <summary>The crewman whose duty is to fly a ship.</summary>
    private EntityUid? PilotOf(EntityUid ship)
    {
        var crews = SEntMan.EntityQueryEnumerator<WGPilotDutyComponent, WGCrewComponent, TransformComponent>();
        while (crews.MoveNext(out var uid, out _, out var crew, out var xform))
        {
            if (xform.GridUid == ship && crew.Duty == WGCrewDuties.Pilot)
                return uid;
        }

        return null;
    }

    /// <summary>Whether a gunner aboard has measured how far the ship's guns carry.</summary>
    private bool GunsMeasured(EntityUid ship)
    {
        var gunners = SEntMan.EntityQueryEnumerator<WGGunnerDutyComponent, TransformComponent>();
        while (gunners.MoveNext(out _, out var duty, out var xform))
        {
            if (xform.GridUid == ship && duty.Reach < float.MaxValue)
                return true;
        }

        return false;
    }

    /// <summary>What a ship, its pilots and its gunners are doing, for a failed wait.</summary>
    private string Describe(EntityUid ship)
    {
        var tactics = Server.System<WGShipTacticsSystem>();
        var alerts = Server.System<WGCrewAlertSystem>();
        var text = $"ship {ship}: pack of {tactics.PackOf(ship).Count}, focus {tactics.FocusOf(ship)}, quarry {tactics.QuarryOf(ship)}, "
            + $"play {tactics.PlayOf(ship)}, role {tactics.RoleOf(ship)}, stance {tactics.StanceOf(ship)}";
        var crews = SEntMan.EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (crews.MoveNext(out var uid, out var crew, out var xform))
        {
            if (xform.GridUid != ship)
                continue;

            if (SEntMan.TryGetComponent(uid, out WGPilotDutyComponent? pilot))
            {
                text += $"\n  pilot {uid}: {crew.Duty}, at helm {pilot.AtHelm}, orders {pilot.Orders} {pilot.OrbitKind} round {pilot.LoiterCenter?.EntityId}, "
                    + $"told {pilot.FocusTarget}, hostile ships {string.Join(", ", alerts.GetHostileShips(ship, crew.Group))}";
            }

            if (SEntMan.TryGetComponent(uid, out WGGunnerDutyComponent? gunner))
                text += $"\n  gunner {uid}: {crew.Duty}, at console {gunner.AtConsole}, reach {gunner.Reach}";
        }

        return text;
    }

    /// <summary>A pack busy with one vessel sends one ship after another that shoots at it from far off; the rest fight on, and it stays one pack in formation or not.</summary>
    [Test]
    public async Task APackSendsAShipAfterADistantShooter([Values] bool formation)
    {
        EntityUid encounter = default, near = default, far = default;
        var tactics = Server.System<WGShipTacticsSystem>();
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestHuntProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-31000, -27000), MapData.MapId), out encounter), Is.True);
        });
        await RunTicks(120);
        var ships = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships.Values.Select(ship => ship.Grid).ToArray();
        await Server.WaitAssertion(() =>
        {
            var escorts = Server.System<WGCrewEscortSystem>();
            if (!formation)
            {
                // Out of formation, ships of one company are a pack by their shared target.
                foreach (var ship in ships)
                    SEntMan.EnsureComponent<CompanyComponent>(ship).CompanyName = "PDV";

                // By the ship they belong to, as a formation goes: one off the deck just then would hold it together.
                var crewmen = Server.System<WGCrewSystem>();
                var crews = SEntMan.EntityQueryEnumerator<WGCrewComponent>();
                while (crews.MoveNext(out var uid, out var crew))
                {
                    if (crewmen.HomeGrid(uid, crew) is { } home && ships.Contains(home))
                        crew.Battlegroup = string.Empty;
                }

                escorts.Invalidate();
            }

            Assert.That(escorts.AreInFormation(ships[0], ships[1]), Is.EqualTo(formation));
            foreach (var key in new[] { "one", "two", "three" })
                Server.System<WGEncounterSystem>().SetOrders(encounter, key, new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Hold } });
            var at = Server.System<SharedTransformSystem>().GetWorldPosition(ships[0]);
            near = SpawnPrey(at + new Vector2(0f, 400f));
            far = SpawnPrey(at + new Vector2(0f, 3500f));
            foreach (var ship in ships)
                Hit(ship, near);
        });
        await WaitUntilServer(() => tactics.PackOf(ships[0]).Count == 3 && tactics.FocusOf(ships[0]) == near, 900,
            () => $"near {near}, exists {SEntMan.EntityExists(near)}\n{string.Join('\n', ships.Select(Describe))}");
        await Server.WaitAssertion(() => Hit(ships[0], far));
        await WaitUntilServer(() => ships.Any(ship => tactics.QuarryOf(ship) == far)
            && SEntMan.EntityQuery<WGPilotDutyComponent>().Any(duty => duty.FocusTarget == far && duty.LoiterCenter?.EntityId == far), 900,
            () => $"near {near}, far {far}\n{string.Join('\n', ships.Select(Describe))}");
        await Server.WaitAssertion(() =>
        {
            Assert.That(ships.Count(ship => tactics.QuarryOf(ship) == far), Is.EqualTo(1), "One ship goes.");
            Assert.That(ships.Where(ship => tactics.QuarryOf(ship) == null).Select(ship => tactics.FocusOf(ship)), Is.All.EqualTo(near), "The rest stay on theirs.");
            Assert.That(SEntMan.EntityQuery<WGPilotDutyComponent>().Count(duty => duty.FocusTarget == near), Is.EqualTo(2));

            var start = Server.ResolveDependency<IGameTiming>().CurTime;
            tactics.Plan(start + TimeSpan.FromSeconds(1));
            Assert.That(ships.Count(ship => tactics.QuarryOf(ship) == far), Is.EqualTo(1));
            Assert.That(ships.Select(ship => tactics.PackOf(ship).Count), Is.All.EqualTo(3), "The hunter is still of the pack.");

            // The hunt runs out: the hunter is sent back to the pack's target, and the pack does not follow it to its quarry.
            var now = start + TimeSpan.FromMinutes(3);
            tactics.Plan(now);
            Assert.That(ships.Any(ship => tactics.QuarryOf(ship) == far), Is.False);
            Assert.That(SEntMan.EntityQuery<WGPilotDutyComponent>().Count(duty => duty.FocusTarget == near), Is.EqualTo(3));
            tactics.Plan(now + TimeSpan.FromSeconds(1));
            Assert.That(ships.Select(ship => tactics.FocusOf(ship)), Is.All.EqualTo(near));
            Assert.That(ships.Select(ship => tactics.PackOf(ship).Count), Is.All.EqualTo(3), "On its way back too.");
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(near);
            SEntMan.DeleteEntity(far);
        });
        await RunTicks(10);
    }
}
