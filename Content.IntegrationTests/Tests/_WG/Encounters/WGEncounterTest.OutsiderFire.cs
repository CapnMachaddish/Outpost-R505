#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Encounters;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._WG.Encounters;

public sealed partial class WGEncounterTest
{
    private static ProtoId<WGEncounterPrototype> WGTestFireReaverProto => "WGTestFireReaver";

    [TestPrototypes]
    private const string OutsiderFirePrototypes = @"
- type: wgEncounter
  id: WGTestFireReaver
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: reaver
    vessel: WGDredger
    company: WGAshfallReavers
";

    /// <summary>
    /// A ship fighting a patrol's enemy nearby is no enemy of the patrol: its rounds through the attack zone are let
    /// pass and its hits on the enemy vouch for it. Fire with no enemy in it, or only a far-off one, is still an attack.
    /// </summary>
    [Test]
    public async Task FireAtThePatrolsEnemyIsNoAttackOnThePatrol()
    {
        EntityUid patrolEncounter = default, reaverEncounter = default, farEncounter = default;
        EntityUid fighter = default, loner = default, stranger = default;
        WGEncounterShipState patrol = default!, reaver = default!, far = default!;

        EntityUid Ship(Vector2 at)
        {
            var grid = Server.System<SharedMapSystem>().CreateGridEntity(MapData.MapId);
            Server.System<SharedMapSystem>().SetTile(grid, Vector2i.Zero, new Tile(1));
            Server.System<SharedTransformSystem>().SetCoordinates(grid.Owner, new EntityCoordinates(MapData.MapUid, at));
            SEntMan.EnsureComponent<CompanyComponent>(grid.Owner).CompanyName = "USSP";
            return grid.Owner;
        }

        // A round from a ship's gun, left hanging inside the patrol's attack zone.
        void Round(EntityUid from)
        {
            var gun = SEntMan.SpawnAttachedTo("SheetSteel1", new EntityCoordinates(from, new Vector2(0.5f)));
            var centre = Server.System<SharedTransformSystem>().GetWorldPosition(patrol.Grid);
            var round = SEntMan.Spawn("BulletKinetic", new MapCoordinates(centre + new Vector2(150f, 0f), MapData.MapId));
            var projectile = SEntMan.GetComponent<ProjectileComponent>(round);
            projectile.Weapon = gun;
            projectile.Shooter = gun;
            SEntMan.RemoveComponent<TimedDespawnComponent>(round);
        }

        bool Vouched(EntityUid vessel)
        {
            var query = new WGCrewFriendlyFireQueryEvent(patrol.Grid, vessel);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref query);
            return query.Friendly;
        }

        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var system = Server.System<WGEncounterSystem>();
            Assert.That(system.TrySpawn(prototypes.Index<WGEncounterPrototype>(WGTestStoryIffProto), new MapCoordinates(new Vector2(45000, 45000), MapData.MapId), out patrolEncounter), Is.True, "The patrol should spawn.");
            // One enemy of the patrol's near enough to be in a fight beside it, and one well past that.
            Assert.That(system.TrySpawn(prototypes.Index<WGEncounterPrototype>(WGTestFireReaverProto), new MapCoordinates(new Vector2(46500, 45000), MapData.MapId), out reaverEncounter), Is.True, "The near Reaver should spawn.");
            Assert.That(system.TrySpawn(prototypes.Index<WGEncounterPrototype>(WGTestFireReaverProto), new MapCoordinates(new Vector2(45000, 50000), MapData.MapId), out farEncounter), Is.True, "The far Reaver should spawn.");
            patrol = SEntMan.GetComponent<WGEncounterComponent>(patrolEncounter).Ships["patrol"];
            reaver = SEntMan.GetComponent<WGEncounterComponent>(reaverEncounter).Ships["reaver"];
            far = SEntMan.GetComponent<WGEncounterComponent>(farEncounter).Ships["reaver"];
            // All well outside the patrol's zones.
            fighter = Ship(new Vector2(46000, 45000));
            loner = Ship(new Vector2(44000, 45000));
            stranger = Ship(new Vector2(45000, 46000));
            Server.System<SharedTransformSystem>().SetCoordinates(SEntMan.GetEntity(Player), new EntityCoordinates(fighter, new Vector2(0.5f)));
        });

        // Hulls are built over several ticks, and one still being built has no company and watches nothing.
        var built = false;
        for (var tick = 0; tick < 600 && !built; tick++)
        {
            await RunTicks(1);
            await Server.WaitPost(() => built = new[] { patrol, reaver, far }
                .All(ship => !ship.Building && SEntMan.HasComponent<CompanyComponent>(ship.Grid)));
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(built, Is.True, "The patrol and both Reavers should be built.");
            Assert.That(Server.System<WGCrewAlertSystem>().ReportIncomingFire(reaver.Grid, reaver.Group, fighter), Is.True,
                "The Reavers should take the ship that fired on them for an enemy.");
            Assert.That(Server.System<WGCrewAlertSystem>().ReportIncomingFire(far.Grid, far.Group, stranger), Is.True,
                "The far Reavers should take the ship that fired on them for an enemy.");
            Round(fighter);
            Round(loner);
            Round(stranger);
        });

        // A ship judges every round in flight at once, so when it has answered these two it has judged the fighter's too.
        var answered = false;
        for (var tick = 0; tick < 600 && !answered; tick++)
        {
            await RunTicks(1);
            await Server.WaitPost(() =>
            {
                var alerts = Server.System<WGCrewAlertSystem>();
                answered = alerts.IsHostileShip(patrol.Grid, patrol.Group, loner) && alerts.IsHostileShip(patrol.Grid, patrol.Group, stranger);
            });
        }

        await Server.WaitAssertion(() =>
        {
            var alerts = Server.System<WGCrewAlertSystem>();
            Assert.That(alerts.IsHostileShip(patrol.Grid, patrol.Group, fighter), Is.False, "The patrol turned on a ship fighting the Reavers.");
            Assert.That(alerts.IsHostileShip(patrol.Grid, patrol.Group, loner), Is.True, "Fire with no enemy in it is still an attack.");
            Assert.That(alerts.IsHostileShip(patrol.Grid, patrol.Group, stranger), Is.True,
                "A fight with Reavers too far off to be the same one excused the round.");

            Assert.That(Vouched(fighter), Is.False, "Nothing has hit the Reavers yet.");
            Hit(reaver.Grid, fighter);
            Hit(reaver.Grid, fighter);
            Assert.That(Vouched(fighter), Is.True, "Hits on the patrol's enemy in another encounter should vouch for the ship.");

            // Claimed under its deed, the struck ship leaves its encounter; the hits on it go on counting.
            Assert.That(Server.System<WGEncounterSystem>().Free(reaver.Grid), Is.True, "The Reaver ship should come loose.");
            Assert.That(Vouched(fighter), Is.True, "Hits lost their credit when the struck ship left its encounter.");

            Server.System<SharedTransformSystem>().SetCoordinates(SEntMan.GetEntity(Player), new EntityCoordinates(MapData.MapUid, Vector2.Zero));
            Server.System<WGEncounterSystem>().End(patrolEncounter);
            Server.System<WGEncounterSystem>().End(reaverEncounter);
            Server.System<WGEncounterSystem>().End(farEncounter);
            SEntMan.DeleteEntity(fighter);
            SEntMan.DeleteEntity(loner);
            SEntMan.DeleteEntity(stranger);
            // A freed hull is no longer the encounter's to remove.
            SEntMan.DeleteEntity(reaver.Grid);
        });
        await RunTicks(10);
    }
}
