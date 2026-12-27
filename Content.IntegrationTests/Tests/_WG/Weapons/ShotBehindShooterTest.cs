using System.Collections.Generic;
using System.Numerics;
using Content.Shared.Damage;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>A bullet's hitbox must not trail behind it, into whoever stands behind the shooter.</summary>
[TestFixture]
public sealed class ShotBehindShooterTest
{
    [TestCase(0.4f)]
    [TestCase(0.6f)]
    public async Task BulletHitsInFrontAndNotBehind(float distance)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var origin = new MapCoordinates(new Vector2(200f, 200f), map.MapId);
        EntityUid behind = default, front = default;

        await server.WaitPost(() =>
        {
            var shooter = em.Spawn("MobHuman", origin);
            behind = em.Spawn("MobHuman", origin.Offset(new Vector2(-distance, 0f)));
            front = em.Spawn("MobHuman", origin.Offset(new Vector2(2f, 0f)));
            var bullet = em.Spawn("Bullet762x51mmFMJ", origin);
            em.System<SharedGunSystem>().ShootProjectile(bullet, Vector2.UnitX, Vector2.Zero, shooter, shooter);
        });
        await server.WaitRunTicks(10);

        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(PiercingDamage(em, behind), Is.Zero, "The person behind the shooter was hit.");
            Assert.That(PiercingDamage(em, front), Is.Positive, "The person in front was not hit.");
        }));

        await pair.CleanReturnAsync();
    }

    /// <summary>Only what the bullet does, as the test map's vacuum hurts everyone too.</summary>
    private static float PiercingDamage(IEntityManager em, EntityUid uid)
    {
        return em.GetComponent<DamageableComponent>(uid).Damage.DamageDict.GetValueOrDefault("Piercing").Float();
    }
}
