#nullable enable
using Content.Server._WG.LiveFixes;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>A grappling gun whose hook is deleted without an ungrapple lets go of it, and takes its hook with it when it goes.</summary>
[TestFixture]
[TestOf(typeof(WGGrapplingHookCleanupSystem))]
public sealed class WGGrapplingHookCleanupTest
{
    /// <summary>A palm grapple put away while its hook is in flight leaves no hook behind.</summary>
    [Test]
    public async Task DeletedGunTakesItsHook()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid gun = default, hook = default;

        await server.WaitPost(() =>
        {
            gun = entMan.Spawn("WGAugmentGrapplingGun", new MapCoordinates(0, 0, map.MapId));
            hook = entMan.Spawn("GrapplingHook", new MapCoordinates(5, 0, map.MapId));
            entMan.GetComponent<ProjectileComponent>(hook).Weapon = gun;
            entMan.GetComponent<GrapplingGunComponent>(gun).Projectile = hook;
            entMan.DeleteEntity(gun);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() => Assert.That(entMan.Deleted(hook), "The hook outlived its gun."));

        await pair.CleanReturnAsync();
    }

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
            gun = entMan.Spawn("WeaponGrapplingGun", new MapCoordinates(0, 0, map.MapId));
            hook = entMan.Spawn("GrapplingHook", new MapCoordinates(5, 0, map.MapId));
            entMan.GetComponent<ProjectileComponent>(hook).Weapon = gun;
            entMan.GetComponent<GrapplingGunComponent>(gun).Projectile = hook;

            entMan.DeleteEntity(hook);
            Assert.That(entMan.GetComponent<GrapplingGunComponent>(gun).Projectile, Is.Null,
                "The gun still points at its deleted hook.");

            // A hook the gun no longer holds leaves the gun alone.
            other = entMan.Spawn("GrapplingHook", new MapCoordinates(5, 0, map.MapId));
            hook = entMan.Spawn("GrapplingHook", new MapCoordinates(6, 0, map.MapId));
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
