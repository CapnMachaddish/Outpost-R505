using System.Numerics;
using Content.Client._WG.Howitzer;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._WG.ShipModules;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Howitzer;

/// <summary>Fires the mounted howitzer through light plating and watches the loader on a connected client.</summary>
[TestFixture]
public sealed class WGHowitzerTest
{
    private static readonly ProtoId<DamageTypePrototype> Structural = "Structural";

    [Test]
    public async Task PenetratesAndReloads()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var turret = EntityUid.Invalid;
        var plating = EntityUid.Invalid;
        var target = EntityUid.Invalid;
        var beside = EntityUid.Invalid;
        var aim = new EntityCoordinates(map.Grid.Owner, 3.5f, 0.5f);

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            for (var x = 0; x <= 4; x++)
            for (var y = 0; y <= 1; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            EntityUid Place(string id, int x, int y = 0) =>
                em.SpawnAttachedTo(id, new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f));

            var ship = maps.CreateGridEntity(map.MapId);
            maps.SetTile(ship, Vector2i.Zero, map.Tile.Tile);
            maps.SetTile(ship, new Vector2i(0, 1), map.Tile.Tile);
            var transform = server.System<SharedTransformSystem>();
            transform.SetWorldPosition(ship.Owner, transform.GetWorldPosition(map.Grid.Owner) - new Vector2(12f, 0f));
            var mountAt = new EntityCoordinates(ship.Owner, 0.5f, 0.5f);
            var viewer = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship.Owner, 0.5f, 1.5f));
            server.PlayerMan.SetAttachedEntity(pair.Player!, viewer);
            em.SpawnAttachedTo("HardpointBallisticMedium", mountAt);
            turret = em.SpawnAttachedTo("WGWeaponTurretHowitzer", mountAt);
            plating = Place("WallShuttle", 0);
            target = Place("WGWallDurasteel", 3);
            beside = Place("WGWallDurasteel", 3, 1);
            var mount = em.GetComponent<HardpointAnchorableOnlyComponent>(turret);
            Assert.That(mount.CompatibleSizes, Is.EqualTo(weaponSizes.Medium));
            Assert.That(mount.CompatibleTypes, Is.EqualTo(weaponTypes.Ballistic));
        });

        await pair.RunTicksSync(15);
        var net = em.GetNetEntity(turret);
        void CheckSprite(string state)
        {
            var uid = client.EntMan.GetEntity(net);
            client.System<WGHowitzerSystem>().FrameUpdate(0f);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
            Assert.That(client.System<SpriteSystem>().LayerGetRsiState((uid, sprite), 0).Name, Is.EqualTo(state));
        }

        await client.WaitAssertion(() => CheckSprite("idle"));
        await server.WaitAssertion(() =>
        {
            var gun = em.GetComponent<GunComponent>(turret);
            Assert.That(gun.ProjectileSpeedModified, Is.GreaterThan(550f));
            var guns = server.System<SharedGunSystem>();
            guns.AttemptShoot(turret, turret, gun, aim);
            var ready = gun.NextFire;
            Assert.That((ready - server.Timing.CurTime).TotalSeconds, Is.EqualTo(2.5).Within(0.01));
            guns.AttemptShoot(turret, turret, gun, aim);
            Assert.That(gun.NextFire, Is.EqualTo(ready));

            var rounds = em.EntityQueryEnumerator<ProjectileComponent>();
            var fired = 0;
            while (rounds.MoveNext(out _, out var projectile))
            {
                if (projectile.Weapon != turret)
                    continue;

                fired++;
                Assert.That(projectile.Damage.DamageDict[Structural].Float(), Is.EqualTo(3200f));
            }

            Assert.That(fired, Is.EqualTo(1));
        });

        await pair.RunTicksSync(3);
        await client.WaitAssertion(() =>
        {
            var flashes = client.EntMan.EntityQueryEnumerator<SpriteComponent, MetaDataComponent>();
            var count = 0;
            while (flashes.MoveNext(out _, out var sprite, out var meta))
            {
                if (meta.EntityPrototype?.ID != "WGHowitzerMuzzleFlash")
                    continue;

                Assert.That(sprite.Offset.X, Is.GreaterThan(0.75f), "The flash should extend past the barrel.");
                count++;
            }

            Assert.That(count, Is.EqualTo(1), "The blocked second shot must not produce another flash.");
        });
        await pair.RunSeconds(0.65f);
        await client.WaitAssertion(() => CheckSprite("firing"));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<DamageableComponent>(plating).TotalDamage.Float(), Is.LessThan(100f));
            // Durasteel's StructuralMetallicStrong resistance absorbs three quarters of structural damage.
            Assert.That(em.GetComponent<DamageableComponent>(target).TotalDamage.Float(), Is.GreaterThan(750f));
            Assert.That(em.GetComponent<DamageableComponent>(beside).TotalDamage.Float(), Is.LessThan(100f));
            Assert.That(server.System<SharedMapSystem>().GetTileRef(map.Grid, new Vector2i(3, 0)).Tile.IsEmpty, Is.False);
        });

        await pair.RunSeconds(2f);
        await client.WaitAssertion(() => CheckSprite("idle"));
        await server.WaitAssertion(() =>
        {
            var gun = em.GetComponent<GunComponent>(turret);
            em.EnsureComponent<WGAmmoFeederBoostedComponent>(turret);
            server.System<SharedGunSystem>().AttemptShoot(turret, turret, gun, aim);
            Assert.That((gun.NextFire - server.Timing.CurTime).TotalSeconds, Is.EqualTo(1.25).Within(0.01));
        });
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() => CheckSprite("firing"));
        await pair.RunSeconds(1f);
        await client.WaitAssertion(() => CheckSprite("idle"));
        await pair.CleanReturnAsync();
    }
}
