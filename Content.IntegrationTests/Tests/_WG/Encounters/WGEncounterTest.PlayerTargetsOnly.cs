#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Shared._WG.Encounters;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>Ships that are there for players, and encounters that fight as one.</summary>
public sealed partial class WGEncounterTest
{
    private static ProtoId<WGEncounterPrototype> WGTestTruceGuardProto => "WGTestTruceGuard";
    private static ProtoId<WGEncounterPrototype> WGTestTruceQuarryProto => "WGTestTruceQuarry";
    private static ProtoId<WGEncounterPrototype> WGTestTruceEscortProto => "WGTestTruceEscort";
    private static ProtoId<WGEncounterPrototype> WGTestTruceReaverProto => "WGTestTruceReaver";

    [TestPrototypes]
    private const string TrucePrototypes = @"
- type: wgEncounter
  id: WGTestTruceGuard
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: guard
    vessel: WGDredger
    warnRange: 600
    attackRange: 400

- type: wgEncounter
  id: WGTestTruceQuarry
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: quarry
    vessel: WGDredger
    side: target
    playerTargetsOnly: true
    warnRange: 600
    attackRange: 400

- type: wgEncounter
  id: WGTestTruceEscort
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: escort
    vessel: WGDredger
    foes: [ WGAshfallReavers ]
    npcTargetsOnly: true
    warnRange: 600
    attackRange: 400

- type: wgEncounter
  id: WGTestTruceReaver
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: quarry
    vessel: WGDredger
    side: target
    playerTargetsOnly: true
    faction: WGAshfallReavers
    warnRange: 600
    attackRange: 400
";

    /// <summary>
    /// Two encounters' ships inside each other's zones take each other for enemies; one that is there for players is
    /// left out of it both ways, and its hull is marked so no NPC crew's stray fire turns it.
    /// </summary>
    [Test]
    public async Task ShipsForPlayersKeepOutOfOtherEncountersFights()
    {
        EntityUid first = default, second = default, quarry = default;
        await Server.WaitAssertion(() =>
        {
            var protos = Server.ResolveDependency<IPrototypeManager>();
            var encounters = Server.System<WGEncounterSystem>();
            var at = new Vector2(31000, -31000);
            Assert.That(encounters.TrySpawn(protos.Index(WGTestTruceGuardProto), new MapCoordinates(at, MapData.MapId), out first), Is.True);
            Assert.That(encounters.TrySpawn(protos.Index(WGTestTruceGuardProto), new MapCoordinates(at + new Vector2(250, 0), MapData.MapId), out second), Is.True);
            Assert.That(encounters.TrySpawn(protos.Index(WGTestTruceQuarryProto), new MapCoordinates(at + new Vector2(0, 250), MapData.MapId), out quarry), Is.True);
        });
        await RunTicks(200);
        await Server.WaitAssertion(() =>
        {
            var alerts = Server.System<WGCrewAlertSystem>();
            var guard = SEntMan.GetComponent<WGEncounterComponent>(first).Ships["guard"];
            var rival = SEntMan.GetComponent<WGEncounterComponent>(second).Ships["guard"];
            var target = SEntMan.GetComponent<WGEncounterComponent>(quarry).Ships["quarry"];

            Assert.That(alerts.GetHostileShips(guard.Grid, guard.Group), Does.Contain(rival.Grid),
                "Two encounters' ships in each other's zones are rivals.");
            Assert.That(alerts.GetHostileShips(guard.Grid, guard.Group), Does.Not.Contain(target.Grid),
                "A ship that is there for players is no rival of another encounter's.");
            Assert.That(alerts.GetHostileShips(target.Grid, target.Group), Is.Empty, "Nor does it take theirs for one.");
            Assert.That(target.PlayerTargetsOnly, Is.True);
            Assert.That(SEntMan.HasComponent<WGCrewTruceComponent>(target.Grid), Is.True, "Its hull carries the truce.");
            Assert.That(SEntMan.HasComponent<WGCrewTruceComponent>(guard.Grid), Is.False);

            var system = Server.System<WGEncounterSystem>();
            system.End(first);
            system.End(second);
            system.End(quarry);
        });
        await RunTicks(10);
    }

    /// <summary>An escort wing limited to its foes, such as a favour's, still fights a ship there for players with its foes aboard.</summary>
    [Test]
    public async Task FoeLimitedEscortsStillFightTheirFoesAmongShipsForPlayers()
    {
        EntityUid wing = default, quarry = default;
        await Server.WaitAssertion(() =>
        {
            var protos = Server.ResolveDependency<IPrototypeManager>();
            var encounters = Server.System<WGEncounterSystem>();
            var at = new Vector2(-31000, -33000);
            Assert.That(encounters.TrySpawn(protos.Index(WGTestTruceEscortProto), new MapCoordinates(at, MapData.MapId), out wing), Is.True);
            Assert.That(encounters.TrySpawn(protos.Index(WGTestTruceReaverProto), new MapCoordinates(at + new Vector2(250, 0), MapData.MapId), out quarry), Is.True);
        });
        await RunTicks(200);
        await Server.WaitAssertion(() =>
        {
            var alerts = Server.System<WGCrewAlertSystem>();
            var escort = SEntMan.GetComponent<WGEncounterComponent>(wing).Ships["escort"];
            var target = SEntMan.GetComponent<WGEncounterComponent>(quarry).Ships["quarry"];
            Assert.That(SEntMan.HasComponent<WGCrewTruceComponent>(target.Grid), Is.True);
            Assert.That(alerts.GetHostileShips(escort.Grid, escort.Group), Does.Contain(target.Grid),
                "A foe-limited escort takes a Reaver there for players for an enemy.");

            var system = Server.System<WGEncounterSystem>();
            system.End(wing);
            system.End(quarry);
        });
        await RunTicks(10);
    }

    /// <summary>An encounter allied to another flies under its battlegroups, so the two sides of one name are one formation.</summary>
    [Test]
    public async Task AlliedEncountersAreOneFormation()
    {
        EntityUid target = default, friends = default;
        await Server.WaitAssertion(() =>
        {
            var protos = Server.ResolveDependency<IPrototypeManager>();
            var encounters = Server.System<WGEncounterSystem>();
            var at = new Vector2(-33000, 31000);
            Assert.That(encounters.TrySpawn(protos.Index(WGTestTruceQuarryProto), new MapCoordinates(at, MapData.MapId), out target), Is.True);
            Assert.That(encounters.TrySpawn(protos.Index(WGTestTruceQuarryProto), new MapCoordinates(at + new Vector2(300, 0), MapData.MapId), out friends), Is.True);
        });
        await RunTicks(30);
        await Server.WaitAssertion(() =>
        {
            var escorts = Server.System<WGCrewEscortSystem>();
            var one = SEntMan.GetComponent<WGEncounterComponent>(target).Ships["quarry"];
            var two = SEntMan.GetComponent<WGEncounterComponent>(friends).Ships["quarry"];
            Assert.That(escorts.AreInFormation(one.Grid, two.Grid), Is.False, "Two encounters are strangers until allied.");

            Server.System<WGEncounterSystem>().Ally(friends, target);
            Assert.That(SEntMan.GetComponent<WGEncounterComponent>(friends).AlliedTo, Is.EqualTo(target));
            Assert.That(escorts.AreInFormation(one.Grid, two.Grid), Is.True, "Allied, the same side of both is one formation.");

            var crews = SEntMan.EntityQuery<WGCrewComponent>().Where(c => c.Group == one.Group || c.Group == two.Group).ToList();
            Assert.That(crews, Is.Not.Empty);
            Assert.That(crews.Select(c => c.Battlegroup).Distinct().Count(), Is.EqualTo(1), "Both crews fly under one battlegroup.");

            var system = Server.System<WGEncounterSystem>();
            system.End(target);
            system.End(friends);
        });
        await RunTicks(10);
    }
}
