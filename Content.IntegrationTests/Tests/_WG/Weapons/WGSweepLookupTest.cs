#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.Weapons.Projectiles;
using Content.Server.Projectiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>
/// Rounds near each other share one lookup of the grids round them. Each still stops at the hull in its own way, one
/// that closes in on it included, and a grid that appears later is found by the next sweep.
/// </summary>
[TestFixture]
[TestOf(typeof(ProjectileSystem))]
public sealed class WGSweepLookupTest
{
    private const float Tick = 1f / 30f;

    [Test]
    public async Task RoundsSharingALookupStopAtTheirOwnHull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var sweep = entities.System<ProjectileSystem>();
            var still = Hull(new Vector2(0f, 10f), Vector2.Zero);
            // Out of the round's own reach this tick: only its approach brings the two together.
            var closing = Hull(new Vector2(10f, 10f), new Vector2(0f, -60f));
            var atStill = Round(new Vector2(0.5f, 6f));
            var atClosing = Round(new Vector2(10.5f, 3f));
            var atNothing = Round(new Vector2(5.5f, 6f));

            sweep.SweepProjectiles(Tick);
            Assert.Multiple(() =>
            {
                Assert.That(HeldOn(atStill), Is.EqualTo(still));
                Assert.That(HeldOn(atClosing), Is.EqualTo(closing));
                Assert.That(HeldOn(atNothing), Is.Null, "A round with nothing in its way was stopped.");
            });

            var late = Hull(new Vector2(5f, 10f), Vector2.Zero);
            sweep.SweepProjectiles(Tick);
            Assert.That(HeldOn(atNothing), Is.EqualTo(late), "A hull that appeared since the last sweep was missed.");

            entities.DeleteEntity(map.MapUid);
        });

        await pair.CleanReturnAsync();

        EntityUid Hull(Vector2 at, Vector2 velocity)
        {
            return entities.SpawnAttachedTo("WallSolid", new EntityCoordinates(Grid(entities, map, at, velocity), 0.5f, 0.5f));
        }

        EntityUid Round(Vector2 at) => Fire(entities, map, at);

        EntityUid? HeldOn(EntityUid round) => Held(entities, round);
    }

    /// <summary>
    /// The engine keeps a grid's own tile fixtures out of every tree, so its raycast, which the sweep used to go by, never
    /// meets bare floor. The sweep must not either, on an unshielded hull closing in or drawing away. A wall on the same
    /// hull is met only when the two come together within the tick.
    /// </summary>
    [TestCase(-60f)]
    [TestCase(60f)]
    public async Task UnshieldedMovingHullStopsRoundsOnlyWithWhatStandsOnIt(float hullSpeed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var sweep = entities.System<ProjectileSystem>();
            var physics = entities.System<SharedPhysicsSystem>();
            var hullVelocity = new Vector2(0f, hullSpeed);
            var bare = Grid(entities, map, new Vector2(20f, 8f), hullVelocity);
            var walled = Grid(entities, map, new Vector2(30f, 11f), hullVelocity);
            var wall = entities.SpawnAttachedTo("WallSolid", new EntityCoordinates(walled, 0.5f, 0.5f));
            var atBare = Fire(entities, map, new Vector2(20.5f, 6f));
            var atWall = Fire(entities, map, new Vector2(30.5f, 6f));

            Assert.That(entities.GetComponent<FixturesComponent>(bare).Fixtures, Is.Not.Empty, "The hull has no fixture of its own.");
            var ray = new CollisionRay(new Vector2(20.5f, 6f), Vector2.UnitY, -1);
            Assert.That(physics.IntersectRay(map.MapId, ray, 10f, atBare, false).Select(hit => hit.HitEntity), Does.Not.Contain(bare),
                "The engine's raycast meets bare hull now, so the sweep has to cast through it as well.");

            sweep.SweepProjectiles(Tick);
            Assert.Multiple(() =>
            {
                Assert.That(Held(entities, atBare), Is.Null, "A round was stopped by bare floor.");
                Assert.That(Held(entities, atWall), Is.EqualTo(hullSpeed < 0f ? wall : (EntityUid?) null));
            });

            entities.DeleteEntity(map.MapUid);
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid? Held(IEntityManager entities, EntityUid round)
    {
        return entities.TryGetComponent(round, out WGSweepHoldComponent? hold) ? hold.Target : null;
    }

    /// <summary>A free-floating hull of one tile.</summary>
    private static EntityUid Grid(IEntityManager entities, TestMapData map, Vector2 at, Vector2 velocity)
    {
        var maps = entities.System<SharedMapSystem>();
        var physics = entities.System<SharedPhysicsSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
        entities.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, at);
        physics.SetBodyType(grid.Owner, BodyType.Dynamic);
        physics.SetLinearVelocity(grid.Owner, velocity);
        return grid.Owner;
    }

    private static EntityUid Fire(IEntityManager entities, TestMapData map, Vector2 at)
    {
        var physics = entities.System<SharedPhysicsSystem>();
        var round = entities.Spawn("20mmBullet", new MapCoordinates(at, map.MapId));
        physics.SetLinearVelocity(round, new Vector2(0f, 192f));
        physics.WakeBody(round);
        return round;
    }
}
