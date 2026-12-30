#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.ShipTactics;
using Content.Shared._WG.Encounters;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>
/// A hull that is defended keeps a tally of its attackers: the bigger ship that does more damage is the one its
/// defenders go for, and a guard holding station shifts into that ship's line of fire and back to its post.
/// </summary>
public sealed partial class WGEncounterTest
{
    private static ProtoId<WGEncounterPrototype> WGTestBastionProto => "WGTestBastion";

    [TestPrototypes]
    private const string DefencePrototypes = @"
- type: mobTrait
  id: WGTestDoctrineGuard
  layer: Ability
  components:
  - type: WGShipDoctrine
    guardArc: 180
    guardSpeed: 25
    threatSize: 0.75
    withdrawHull: 0
    withdrawOnShield: false

- type: wgEncounter
  id: WGTestBastion
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: hub
    vessel: WGDredger
    side: raiders
    skill: Regular
    evades: false
    platform: true
    playerTargetsOnly: true
    traits: [ WGTestDoctrineGuard ]
    objectives:
    - kind: Hold
  - key: battery
    vessel: WGDredger
    offset: 300, 0
    side: raiders
    skill: Regular
    evades: false
    platform: true
    playerTargetsOnly: true
    traits: [ WGTestDoctrineGuard ]
    objectives:
    - kind: Hold
";

    [Test]
    public async Task AGuardStandsInTheLineOfFireOfTheGreatestThreat()
    {
        EntityUid encounter = default, gunboat = default, cruiser = default;
        var tactics = Server.System<WGShipTacticsSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var at = new Vector2(-45000, -37000);
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index(WGTestBastionProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(at, MapData.MapId), out encounter), Is.True);
            gunboat = SpawnHull(at + new Vector2(0, 900), 1);
            cruiser = SpawnHull(at + new Vector2(0, -900), 22);
        });

        // The crews take their helms and numob puts their doctrine on.
        await RunTicks(120);
        var ships = SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships;
        var (hub, battery) = (ships["hub"].Grid, ships["battery"].Grid);
        var post = Vector2.Zero;
        await Server.WaitAssertion(() =>
        {
            tactics.SetGuard(battery, hub);
            post = transform.GetWorldPosition(battery);

            // The gunboat lands more shots, the cruiser fewer; the cruiser's size makes it the greater threat.
            Hit(hub, gunboat, 50f, 3);
            Hit(hub, cruiser, 100f, 1);
            Assert.That(tactics.ThreatOf(hub, cruiser), Is.GreaterThan(tactics.ThreatOf(hub, gunboat)));
            Assert.That(tactics.TopThreat(hub, new[] { gunboat, cruiser }, null), Is.EqualTo(cruiser));
            Assert.That(tactics.TopThreat(hub, new[] { gunboat }, null), Is.EqualTo(gunboat), "Of the ships it may be sent at.");
        });

        await WaitUntilServer(() => tactics.BlockedBy(battery) == cruiser, 300);
        // It leaves its post to the east for the cruiser's side of the hub, to the south.
        await WaitUntilServer(() => (transform.GetWorldPosition(battery) - transform.GetWorldPosition(hub)).Y < -150f, 3000);
        await Server.WaitAssertion(() =>
        {
            var pilot = SEntMan.EntityQuery<WGPilotDutyComponent>().Single(duty => duty.HoldFace == cruiser);
            Assert.That(pilot.HoldSpeed, Is.EqualTo(25f), "It shifts at its doctrine's speed.");

            // A hit on the guard counts toward the hull it defends, and the gunboat now does far more harm.
            Hit(battery, gunboat, 400f, 5);
            Assert.That(tactics.TopThreat(hub, new[] { gunboat, cruiser }, cruiser), Is.EqualTo(gunboat));
        });

        await WaitUntilServer(() => tactics.BlockedBy(battery) == gunboat, 300);
        await Server.WaitAssertion(() =>
        {
            SEntMan.DeleteEntity(gunboat);
            SEntMan.DeleteEntity(cruiser);
        });

        // With nobody left to stand against it goes back to its post.
        await WaitUntilServer(() => tactics.BlockedBy(battery) == null, 4000);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Vector2.Distance(transform.GetWorldPosition(battery), post), Is.LessThan(40f));
            Assert.That(tactics.ThreatsTo(hub), Is.Empty);

            // A stray hit by one of its own guards is no attack on the hull.
            Hit(hub, battery, 500f, 1);
            Assert.That(tactics.ThreatOf(hub, battery), Is.EqualTo(0f));
            Server.System<WGEncounterSystem>().End(encounter);
        });
        await RunTicks(10);
    }

    /// <summary>A square grid of a side's length in tiles, for a defended hull to be attacked by.</summary>
    private EntityUid SpawnHull(Vector2 at, int side)
    {
        var maps = Server.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(MapData.MapId);
        for (var x = 0; x < side; x++)
        {
            for (var y = 0; y < side; y++)
                maps.SetTile(grid, new Vector2i(x, y), new Tile(1));
        }

        Server.System<SharedTransformSystem>().SetCoordinates(grid.Owner, new EntityCoordinates(MapData.MapUid, at));
        return grid.Owner;
    }

    /// <summary>Lands ship weapon hits of one vessel on another.</summary>
    private void Hit(EntityUid victim, EntityUid attacker, float damage, int times)
    {
        for (var i = 0; i < times; i++)
        {
            var ev = new WGCrewHullHitEvent(victim, attacker, damage);
            SEntMan.EventBus.RaiseLocalEvent(victim, ref ev, true);
        }
    }
}
