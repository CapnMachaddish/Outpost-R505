#nullable enable
using System.Numerics;
using Content.Server._WG.Weapons;
using Content.Shared.Construction.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>
/// A crowbar moves a loose ship gun out of a wall to a clear tile beside the user, but never a bolted one, one a wrench
/// can't unbolt, or one on another grid than the user's.
/// </summary>
[TestFixture]
[TestOf(typeof(WGLooseShipGunSystem))]
public sealed class LooseShipGunTest
{
    private const string Gun = "WeaponTurretSunder";

    [Test]
    public async Task CrowbarFreesALooseGun()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var guns = server.System<WGLooseShipGunSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var stuck = new Vector2(3.5f, 2.5f);
        EntityUid gun = default, user = default, crowbar = default, other = default;

        await server.WaitPost(() =>
        {
            Drydock.DrydockTest.SetFloor(pair, grid, 6);
            Drydock.DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(3, 2));
            gun = Drydock.DrydockTest.SpawnAnchored(pair, grid, Gun, new Vector2i(3, 2));
            user = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
            crowbar = em.SpawnAttachedTo("Crowbar", new EntityCoordinates(grid, 2.5f, 2.5f));
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(guns.TryFree(gun, user, crowbar), Is.False, "A crowbar moved a gun that is bolted down.");

            xforms.Unanchor(gun);
            xforms.SetLocalPosition(gun, stuck);
            other = server.System<SharedMapSystem>().CreateGridEntity(map.MapId);
            Drydock.DrydockTest.SetFloor(pair, other, 6);
            xforms.SetCoordinates(user, new EntityCoordinates(other, 2.5f, 2.5f));

            // All before the next tick. With one wall and nothing around it, the gun is pushed out on the far side at once,
            // out of reach, and the overlapping grids push apart.
            Assert.That(em.GetComponent<TransformComponent>(user).GridUid, Is.EqualTo(other));
            Assert.That(em.GetComponent<TransformComponent>(gun).GridUid, Is.EqualTo(grid), "Precondition: the gun still lies on its own grid.");
            Assert.That((xforms.GetWorldPosition(user) - xforms.GetWorldPosition(gun)).Length(), Is.LessThan(1.5f),
                "Precondition: the gun is in reach, so only the grid is in the way.");
            Assert.That(guns.TryFree(gun, user, crowbar), Is.False, "A gun was taken onto another grid.");

            em.DeleteEntity(other);
            user = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
            Assert.That(guns.TryFree(gun, user, crowbar), "The wedged gun didn't come free.");
            var xform = em.GetComponent<TransformComponent>(gun);
            Assert.Multiple(() =>
            {
                Assert.That(xform.GridUid, Is.EqualTo(grid));
                Assert.That(xform.Anchored, Is.False);
                Assert.That((xform.LocalPosition - stuck).Length(), Is.GreaterThan(0.9f), "The gun is still in the wall.");
            });

            // One a wrench can't unbolt stays put.
            em.RemoveComponent<AnchorableComponent>(gun);
            Assert.That(guns.TryFree(gun, user, crowbar), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A gun wider than a tile isn't reached through a wall it overlaps, and lands clear of walls with all of it.</summary>
    [Test]
    public async Task WideGunNeedsReachAndRoom()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var guns = server.System<WGLooseShipGunSystem>();
        var xforms = server.System<SharedTransformSystem>();
        EntityUid gun = default, near = default, behind = default, crowbar = default;

        await server.WaitPost(() =>
        {
            Drydock.DrydockTest.SetFloor(pair, grid, 8);
            for (var y = 0; y < 8; y++)
                Drydock.DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(4, y));

            // Half a tile of it in the wall, its centre on the near side.
            gun = Drydock.DrydockTest.SpawnAnchored(pair, grid, "WeaponTurretDymere", new Vector2i(3, 3));
            xforms.Unanchor(gun);
            xforms.SetLocalPosition(gun, new Vector2(3.8f, 3.5f));
            near = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 3.5f));
            behind = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 5.2f, 3.5f));
            crowbar = em.SpawnAttachedTo("Crowbar", new EntityCoordinates(grid, 2.5f, 3.5f));
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(guns.TryFree(gun, behind, crowbar), Is.False, "The gun was levered from behind the wall.");
            Assert.That(guns.TryFree(gun, near, crowbar), "The gun didn't come free from its own side.");
            Assert.That(em.GetComponent<TransformComponent>(gun).LocalPosition.X, Is.LessThanOrEqualTo(3.3f),
                "The gun still overlaps the wall.");
        });

        await pair.CleanReturnAsync();
    }
}
