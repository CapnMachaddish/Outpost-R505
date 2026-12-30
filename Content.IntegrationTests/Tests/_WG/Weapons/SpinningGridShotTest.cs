using System.Collections.Generic;
using System.Numerics;
using Content.Server.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>A shot fired aboard a spinning ship doesn't get the ship's spin added to it a second time.</summary>
[TestFixture]
[TestOf(typeof(GunSystem))]
public sealed class SpinningGridShotTest
{
    /// <summary>Tiles from the grid's end, so the gun stands well away from its centre of mass.</summary>
    private const int Length = 41;

    [Test]
    public async Task ShotInheritsNoSpinFromItsOwnGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            var physics = em.System<SharedPhysicsSystem>();
            var guns = em.System<GunSystem>();

            var ship = maps.CreateGridEntity(map.MapId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x < Length; x++)
            {
                tiles.Add((new Vector2i(x, 0), map.Tile.Tile));
            }

            maps.SetTiles(ship.Owner, ship.Comp, tiles);
            physics.SetBodyType(ship.Owner, BodyType.Dynamic);
            physics.SetLinearVelocity(ship.Owner, new Vector2(3f, 0f));
            physics.SetAngularVelocity(ship.Owner, 0.5f);

            var aboard = new EntityCoordinates(ship.Owner, new Vector2(Length - 0.5f, 0.5f));
            var gun = em.SpawnAttachedTo(null, aboard);

            Assert.That((physics.GetMapLinearVelocity(gun) - new Vector2(3f, 0f)).Length(), Is.GreaterThan(5f),
                "Precondition: the gun is not being carried round by the spin.");
            Assert.That(guns.WgInheritedVelocity(gun, aboard).Length(), Is.LessThan(0.01f),
                "A gun at rest on the deck passed the ship's motion to a shot the ship already carries.");

            // A shot that spawns in open space has nothing carrying it, so it takes all of the gun's motion.
            var outside = new EntityCoordinates(map.MapUid, new Vector2(500f, 500f));
            Assert.That((guns.WgInheritedVelocity(gun, outside) - physics.GetMapLinearVelocity(gun)).Length(), Is.LessThan(0.01f),
                "A shot spawned in space lost part of the gun's motion.");
        });

        await pair.CleanReturnAsync();
    }
}
