using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.GridSettle;
using Content.Server._WG.Lattice;
using Content.Server.Shuttles.Components;
using Content.Shared.Maps;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.GridSettle;

/// <summary>A ship with no working thruster is slowed far out from Central and nowhere else.</summary>
[TestFixture]
[TestOf(typeof(WGDeadShipSystem))]
public sealed class WGDeadShipTest
{
    [Test]
    public async Task DeadShipsSlowDownFarOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var dead = server.System<WGDeadShipSystem>();
        EntityUid far = default, near = default;

        EntityUid Ship(float x)
        {
            var maps = server.System<SharedMapSystem>();
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var grid = maps.CreateGridEntity(map.MapId);
            for (var tx = 0; tx < 3; tx++)
            for (var ty = 0; ty < 3; ty++)
                maps.SetTile(grid, grid.Comp, new Vector2i(tx, ty), plating);
            server.System<SharedTransformSystem>().SetWorldPosition(grid, new Vector2(x, 500f));
            server.System<SharedPhysicsSystem>().SetLinearVelocity(grid, new Vector2(5f, 0f));
            var shuttle = em.GetComponent<ShuttleComponent>(grid);
            // Inertia dampeners off, and thrusting as far as the settling of empty ships can tell.
            shuttle.DampingModifier = 0.0075f;
            shuttle.ThrustDirections = DirectionFlag.North;
            return grid;
        }

        await server.WaitAssertion(() =>
        {
            server.System<WGLatticeSystem>().Setup(map.MapUid);
            far = Ship(45000f);
            near = Ship(25000f);
            Assert.That(dead.IsDead(far), Is.True, "A ship with no thruster past every station isn't counted as adrift.");
            Assert.That(dead.IsDead(near), Is.False, "A ship inside the sector's range is counted as adrift.");

            var running = Ship(46000f);
            em.GetComponent<ShuttleComponent>(running).LinearThrusters[0].Add(running);
            Assert.That(dead.IsDead(running), Is.False, "A ship with a working thruster is counted as adrift.");
            em.DeleteEntity(running);

            var jumping = Ship(46000f);
            em.AddComponent<FTLComponent>(jumping);
            Assert.That(dead.IsDead(jumping), Is.False, "A jumping ship is counted as adrift.");
            em.DeleteEntity(jumping);

            var encounter = Ship(46000f);
            em.AddComponent<WGEncounterGridComponent>(encounter);
            Assert.That(dead.IsDead(encounter), Is.False, "An encounter's ship is counted as adrift.");
            em.DeleteEntity(encounter);
        });

        await pair.RunSeconds(30f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGDeadShipComponent>(far), Is.True, "The drifting ship was never reached.");
            Assert.That(em.HasComponent<WGDeadShipComponent>(near), Is.False);
            var slowed = em.GetComponent<PhysicsComponent>(far).LinearVelocity.Length();
            var free = em.GetComponent<PhysicsComponent>(near).LinearVelocity.Length();
            Assert.That(slowed, Is.LessThan(free - 0.5f), $"The ship adrift kept its speed ({slowed} m/s against {free} m/s).");

            em.GetComponent<ShuttleComponent>(far).LinearThrusters[0].Add(far);
        });

        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGDeadShipComponent>(far), Is.False, "A ship whose engines came back is still slowed.");
            em.GetComponent<ShuttleComponent>(far).LinearThrusters[0].Clear();
        });
        await pair.CleanReturnAsync();
    }
}
