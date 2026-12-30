#nullable enable
using System.Numerics;
using Content.Server._Mono.Projectiles.TargetSeeking;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.ShipMissiles;
using Content.Shared._Mono.Company;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

/// <summary>A ship's light rapid-fire guns shoot down the enemy missiles headed for it, and no others.</summary>
public sealed partial class WGCrewTest
{
    [TestPrototypes]
    private const string PointDefencePrototypes = @"
- type: entity
  parent: WeaponLaserTurretL1Phalanx
  id: WGTestPhalanx
  components:
  - type: ApcPowerReceiver
    needsPower: false
";

    /// <summary>A missile hanging in space, fired from a ship and locked on another, that only guns can remove.</summary>
    private EntityUid HangMissile(EntityUid from, EntityUid? target, Vector2 at)
    {
        var missile = SEntMan.SpawnAtPosition("ShipMissileASM150", new EntityCoordinates(MapData.MapUid, at));
        SEntMan.RemoveComponent<WGMissileFlightComponent>(missile);
        SEntMan.RemoveComponent<TimedDespawnComponent>(missile);
        var weapon = SEntMan.SpawnAtPosition(null, new EntityCoordinates(from, new Vector2(1.5f, 1.5f)));
        SEntMan.GetComponent<ProjectileComponent>(missile).Weapon = weapon;
        var seeker = SEntMan.GetComponent<TargetSeekingComponent>(missile);
        Server.System<TargetSeekingSystem>().SetSeekerTarget((missile, seeker), target);
        return missile;
    }

    [Test]
    public async Task PointDefenceShootsDownEnemyMissilesOnly()
    {
        var deck = await CreateDeck(new Vector2(500, 5900), 7, gravity: true);
        var enemy = await CreateDeck(new Vector2(500, 6900), 3, gravity: true);
        var friend = await CreateDeck(new Vector2(500, 4900), 3, gravity: true);
        EntityUid gunner = default;
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<CompanyComponent>(deck).CompanyName = "WGAshfallReavers";
            SEntMan.EnsureComponent<CompanyComponent>(friend).CompanyName = "WGAshfallReavers";
            SEntMan.SpawnAtPosition("WGTestGunnery", new EntityCoordinates(deck, new Vector2(3.5f)));
            SEntMan.SpawnAtPosition("WGTestPhalanx", new EntityCoordinates(deck, new Vector2(6.5f, 6.5f)));
            gunner = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Gunner, new EntityCoordinates(deck, new Vector2(1.5f, 3.5f)), "guns")!.Value;
        });
        await WaitUntil(() => SEntMan.GetComponent<WGGunnerDutyComponent>(gunner).AtConsole, 600, () => Describe(gunner));

        EntityUid hostile = default, friendly = default, own = default, elsewhere = default;
        await Server.WaitPost(() =>
        {
            hostile = HangMissile(enemy, deck, new Vector2(700, 6100));
            friendly = HangMissile(friend, deck, new Vector2(700, 5900));
            own = HangMissile(deck, deck, new Vector2(500, 6200));
            elsewhere = HangMissile(enemy, friend, new Vector2(300, 6100));
        });
        await RunTicks(Ticks(0.6));
        await Server.WaitAssertion(() =>
        {
            var guns = Server.System<WGGunnerDutySystem>();
            Assert.That(guns.EnemyMissile(gunner, deck, "guns", enemy), Is.True);
            Assert.That(guns.EnemyMissile(gunner, deck, "guns", friend), Is.False, "One of its own side's.");
            Assert.That(guns.EnemyMissile(gunner, deck, "guns", deck), Is.False, "Its own.");
            foreach (var missile in guns.InboundMissiles(gunner, deck, "guns"))
                Assert.That(missile, Is.EqualTo(hostile));
        });
        await WaitUntil(() => SEntMan.Deleted(hostile), 900, () => Describe(gunner));
        await RunTicks(Ticks(3));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(friendly), Is.False, "A friend's missile is left alone.");
            Assert.That(SEntMan.Deleted(own), Is.False, "So is its own.");
            Assert.That(SEntMan.Deleted(elsewhere), Is.False, "And an enemy's that is after someone else.");
            // A ship of its own side that has turned on it is no friend any longer.
            Server.System<WGCrewAlertSystem>().ReportHijack(deck, "guns", friend);
            Assert.That(Server.System<WGGunnerDutySystem>().EnemyMissile(gunner, deck, "guns", friend), Is.True);
            // A launcher destroyed with its missile still in flight stays the enemy it was; one the crew never knew is none.
            SEntMan.DeleteEntity(enemy);
            Assert.That(Server.System<WGGunnerDutySystem>().EnemyMissile(gunner, deck, "guns", enemy), Is.True);
            Assert.That(Server.System<WGGunnerDutySystem>().EnemyMissile(gunner, deck, "guns", hostile), Is.False);
            foreach (var uid in new[] { friendly, own, elsewhere })
                SEntMan.DeleteEntity(uid);
        });
    }
}
