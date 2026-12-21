#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server._WG.ShipTactics;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>A crew's ship doctrine is a numob trait: it reaches the pilot, picks the pack's play and sets each ship's temper.</summary>
public sealed partial class WGEncounterTest
{
    private static ProtoId<WGEncounterPrototype> WGTestPincerProto => "WGTestPincer";
    private static ProtoId<WGEncounterPrototype> WGTestRamProto => "WGTestRam";
    private static ProtoId<WGEncounterPrototype> WGTestFactionsProto => "WGTestFactions";

    [TestPrototypes]
    private const string DoctrinePrototypes = @"
- type: mobTrait
  id: WGTestDoctrinePincer
  layer: Ability
  components:
  - type: WGShipDoctrine
    plays: { Pincer: 1 }
    tempers: { Cautious: 1 }

- type: mobTrait
  id: WGTestDoctrineRam
  layer: Ability
  components:
  - type: WGShipDoctrine
    tempers: { Reckless: 1 }
    ramHull: 2
    ramSize: 1000

- type: wgEncounter
  id: WGTestPincer
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: one
    vessel: WGDredger
    side: raiders
    skill: Regular
    playerTargetsOnly: true
    traits: [ WGTestDoctrinePincer ]
  - key: two
    vessel: WGDredger
    offset: 200, 0
    side: raiders
    skill: Regular
    playerTargetsOnly: true
    traits: [ WGTestDoctrinePincer ]

- type: wgEncounter
  id: WGTestFactions
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: reaver
    vessel: WGDredger
    side: reavers
    profile: WGCrewProfilePirate
    playerTargetsOnly: true
  - key: ads
    vessel: WGDredger
    offset: 300, 0
    side: ads
    profile: WGCrewProfileAds
    playerTargetsOnly: true
    traits: [ WGShipTemperCautious ]

- type: wgEncounter
  id: WGTestRam
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: one
    vessel: WGDredger
    side: raiders
    skill: Regular
    playerTargetsOnly: true
    traits: [ WGTestDoctrineRam ]
";

    /// <summary>Every numob trait a crew profile or an encounter ship names exists: they are text, so nothing else checks them.</summary>
    [Test]
    public async Task EveryCrewTraitExists()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            Assert.Multiple(() =>
            {
                foreach (var profile in prototypes.EnumeratePrototypes<WGCrewProfilePrototype>())
                {
                    foreach (var trait in profile.Traits)
                        Assert.That(prototypes.HasIndex<MobTraitPrototype>(trait), Is.True, $"{profile.ID} names the unknown trait {trait}.");
                }

                foreach (var encounter in prototypes.EnumeratePrototypes<WGEncounterPrototype>())
                {
                    foreach (var ship in encounter.Ships)
                    {
                        foreach (var trait in ship.Traits)
                            Assert.That(prototypes.HasIndex<MobTraitPrototype>(trait), Is.True, $"{encounter.ID} {ship.Key} names the unknown trait {trait}.");
                    }
                }
            });
        });
    }

    /// <summary>
    /// A Reaver crew and an ADS crew get their profile's numob traits, on foot and for their ship, and a trait named
    /// on one ship goes on after its profile's.
    /// </summary>
    [Test]
    public async Task ProfilesGiveTheirCrewsTheirTraits()
    {
        EntityUid encounter = default;
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestFactionsProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-31000, -37000), MapData.MapId), out encounter), Is.True);
        });

        // Numob puts the traits on at its next update.
        await RunTicks(60);
        await Server.WaitAssertion(() =>
        {
            var ships = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships;
            var (reavers, automatons) = (0, 0);
            var query = SEntMan.EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == ships["reaver"].Grid)
                {
                    reavers++;
                    var doctrine = SEntMan.GetComponent<WGShipDoctrineComponent>(uid);
                    Assert.That(doctrine.Plays.ContainsKey(WGTacticPlay.Pincer), Is.True, "A Reaver crew flies the wolfpack's plays.");
                    Assert.That(doctrine.ShadowAllies, Is.GreaterThan(0), "And gathers before it goes in.");
                    Assert.That(doctrine.Tempers.ContainsKey(WGTacticTemper.Reckless), Is.True, "Some Reaver ships are reckless.");
                    Assert.That(SEntMan.GetComponent<MobSquadComponent>(uid).Advancers, Is.EqualTo(3), "Reavers press in on foot as raiders do.");
                }
                else if (xform.GridUid == ships["ads"].Grid)
                {
                    automatons++;
                    var doctrine = SEntMan.GetComponent<WGShipDoctrineComponent>(uid);
                    Assert.That(doctrine.Runs, Is.False, "An ADS ship holds its place.");
                    Assert.That(doctrine.WolfAim, Is.EqualTo(WGTacticAim.Engines));
                    Assert.That(doctrine.Tempers.Keys, Is.EquivalentTo(new[] { WGTacticTemper.Cautious }), "The ship's own trait replaced its profile's tempers.");
                    Assert.That(SEntMan.GetComponent<MobCoverComponent>(uid).DuckChance, Is.EqualTo(0f), "An automaton does not duck between bursts.");
                }
            }

            Assert.That(reavers, Is.GreaterThan(0));
            Assert.That(automatons, Is.GreaterThan(0));
            Server.System<WGEncounterSystem>().End(encounter);
        });
        await RunTicks(10);
    }

    /// <summary>
    /// Two ships whose doctrine only knows the pincer take stations on opposite sides of their target, each with the
    /// temper the doctrine pins, and give the stations up when the order is lifted.
    /// </summary>
    [Test]
    public async Task ADoctrineTraitPicksThePlayAndTheTemper()
    {
        EntityUid encounter = default, prey = default;
        var tactics = Server.System<WGShipTacticsSystem>();
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestPincerProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-33000, -37000), MapData.MapId), out encounter), Is.True);
            prey = SpawnPrey(new Vector2(-33000, -36200));
        });

        await RunTicks(120);
        await Server.WaitAssertion(() =>
        {
            foreach (var key in new[] { "one", "two" })
                Assert.That(Server.System<WGEncounterSystem>().SetOrders(encounter, key, Attack(prey)), Is.True);
        });

        var ships = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships;
        var (one, two) = (ships["one"].Grid, ships["two"].Grid);
        await WaitUntilServer(() => tactics.PackOf(one).Count == 2 && tactics.PlayOf(one) == WGTacticPlay.Pincer, 1500);
        await Server.WaitAssertion(() =>
        {
            Assert.That(tactics.TemperOf(one), Is.EqualTo(WGTacticTemper.Cautious));
            Assert.That(tactics.TemperOf(two), Is.EqualTo(WGTacticTemper.Cautious));

            var pilots = new List<WGPilotDutyComponent>();
            var query = SEntMan.EntityQueryEnumerator<WGPilotDutyComponent>();
            while (query.MoveNext(out var uid, out var duty))
            {
                if (duty.FocusTarget != prey)
                    continue;

                pilots.Add(duty);
                Assert.That(SEntMan.HasComponent<WGShipDoctrineComponent>(uid), Is.True, "The trait put the doctrine on the pilot.");
            }

            Assert.That(pilots, Has.Count.EqualTo(2));
            Assert.That(pilots.All(pilot => pilot.AttackStation != null), Is.True, "Each wing holds a station.");
            var (first, second) = (pilots[0].AttackStation!.Value, pilots[1].AttackStation!.Value);
            Assert.That(Vector2.Dot(Vector2.Normalize(first), Vector2.Normalize(second)), Is.LessThan(0f), "The wings stand on opposite sides of the target.");

            foreach (var key in new[] { "one", "two" })
                Server.System<WGEncounterSystem>().SetOrders(encounter, key, new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Hold } });
        });

        await WaitUntilServer(() => tactics.PackOf(one).Count == 0, 600);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<WGPilotDutyComponent>().Any(duty => duty.AttackStation != null || duty.AttackFacing != null), Is.False,
                "No pilot keeps a station or a facing from a fight that is over.");
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(prey);
        });
        await RunTicks(10);
    }

    /// <summary>A reckless crew whose hull is under its doctrine's share stops circling and rams, and stops ramming when the order is lifted.</summary>
    [Test]
    public async Task ARecklessCrewRamsOnceItsHullIsFarEnoughGone()
    {
        EntityUid encounter = default, prey = default;
        var tactics = Server.System<WGShipTacticsSystem>();
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestRamProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-35000, -37000), MapData.MapId), out encounter), Is.True);
            prey = SpawnPrey(new Vector2(-35000, -36200));
        });

        await RunTicks(120);
        await Server.WaitAssertion(() => Assert.That(Server.System<WGEncounterSystem>().SetOrders(encounter, "one", Attack(prey)), Is.True));

        var one = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["one"].Grid;
        await WaitUntilServer(() => tactics.StanceOf(one) == WGTacticStance.Ram, 1500);
        await Server.WaitAssertion(() =>
        {
            Assert.That(tactics.TemperOf(one), Is.EqualTo(WGTacticTemper.Reckless));
            var pilot = SEntMan.EntityQuery<WGPilotDutyComponent>().Single(duty => duty.FocusTarget == prey);
            Assert.That(pilot.Ramming, Is.True, "The pilot flies straight in.");
            Server.System<WGEncounterSystem>().SetOrders(encounter, "one", new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Hold } });
        });

        await WaitUntilServer(() => tactics.PackOf(one).Count == 0, 600);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<WGPilotDutyComponent>().Any(duty => duty.AttackRam), Is.False, "A ship out of the fight rams nobody.");
            Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(prey);
        });
        await RunTicks(10);
    }

    /// <summary>A one-tile grid for a pack to attack.</summary>
    private EntityUid SpawnPrey(Vector2 at)
    {
        var grid = Server.System<SharedMapSystem>().CreateGridEntity(MapData.MapId);
        Server.System<SharedMapSystem>().SetTile(grid, Vector2i.Zero, new Tile(1));
        Server.System<SharedTransformSystem>().SetCoordinates(grid.Owner, new EntityCoordinates(MapData.MapUid, at));
        return grid.Owner;
    }

    /// <summary>An order to attack one vessel.</summary>
    private List<WGCrewObjective> Attack(EntityUid target)
    {
        return new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Attack, Target = SEntMan.GetNetEntity(target) } };
    }
}
