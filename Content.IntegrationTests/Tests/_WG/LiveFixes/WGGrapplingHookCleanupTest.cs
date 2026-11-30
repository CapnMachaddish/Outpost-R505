#nullable enable
using Content.Server._WG.LiveFixes;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>A grappling gun whose hook is deleted without an ungrapple lets go of it.</summary>
[TestFixture]
[TestOf(typeof(WGGrapplingHookCleanupSystem))]
public sealed class WGGrapplingHookCleanupTest
{
    [Test]
    public async Task DeletedHookIsLetGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid gun = default, hook = default, other = default;

        await server.WaitAssertion(() =>
        {
            gun = entMan.SpawnEntity("WeaponGrapplingGun", new MapCoordinates(0, 0, map.MapId));
            hook = entMan.SpawnEntity("GrapplingHook", new MapCoordinates(5, 0, map.MapId));
            entMan.GetComponent<ProjectileComponent>(hook).Weapon = gun;
            entMan.GetComponent<GrapplingGunComponent>(gun).Projectile = hook;

            entMan.DeleteEntity(hook);
            Assert.That(entMan.GetComponent<GrapplingGunComponent>(gun).Projectile, Is.Null,
                "The gun still points at its deleted hook.");

            // A hook the gun no longer holds leaves the gun alone.
            other = entMan.SpawnEntity("GrapplingHook", new MapCoordinates(5, 0, map.MapId));
            hook = entMan.SpawnEntity("GrapplingHook", new MapCoordinates(6, 0, map.MapId));
            entMan.GetComponent<ProjectileComponent>(other).Weapon = gun;
            entMan.GetComponent<GrapplingGunComponent>(gun).Projectile = hook;
            entMan.DeleteEntity(other);
            Assert.That(entMan.GetComponent<GrapplingGunComponent>(gun).Projectile, Is.EqualTo(hook));

            entMan.GetComponent<GrapplingGunComponent>(gun).Projectile = null;
            entMan.DeleteEntity(hook);
            entMan.DeleteEntity(gun);
        });

        await pair.CleanReturnAsync();
    }
}
