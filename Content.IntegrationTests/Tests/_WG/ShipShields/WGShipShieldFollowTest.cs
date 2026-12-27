using System.Numerics;
using Content.Shared._Crescent.ShipShields;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.ShipShields;

/// <summary>Checks a resting hull leaves its shield alone and a moving hull still carries it.</summary>
[TestFixture]
public sealed class WGShipShieldFollowTest
{
    [Test]
    public async Task RestingHullDoesNotMoveShieldAndMovingHullCarriesIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var transform = entities.System<SharedTransformSystem>();
        var physics = entities.System<SharedPhysicsSystem>();
        var console = server.ResolveDependency<IConsoleHost>();
        var grid = map.Grid.Owner;
        var shield = EntityUid.Invalid;
        var shieldMoves = 0;
        var start = Vector2.Zero;

        void OnMove(ref MoveEvent ev)
        {
            if (ev.Sender == shield)
                shieldMoves++;
        }

        await server.WaitPost(() =>
        {
            // An awake dynamic hull at rest, as a crewed ship sits between burns.
            var body = entities.GetComponent<PhysicsComponent>(grid);
            physics.SetBodyType(grid, BodyType.Dynamic, body: body);
            physics.SetFixedRotation(grid, false, body: body);
            physics.SetLinearDamping(grid, body, 0f);
            physics.SetAngularDamping(grid, body, 0f);
            physics.SetSleepingAllowed(grid, body, false);
            console.ExecuteCommand($"shieldentity {grid}");
            shield = entities.GetComponent<ShipShieldedComponent>(grid).Shield;
            transform.OnGlobalMoveEvent += OnMove;
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => shieldMoves = 0);
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(shieldMoves, Is.Zero, "A resting hull must not re-set its shield every tick.");
            // A hull move inside the follow slack raises the grid's move event but must not move the shield.
            transform.SetWorldPosition(grid, transform.GetWorldPosition(grid) + new Vector2(0.002f, 0f));
            Assert.That(shieldMoves, Is.Zero, "A sub-centimetre hull move must not reinsert the perimeter.");
            start = transform.GetWorldPosition(grid);
            physics.SetLinearVelocity(grid, new Vector2(12f, -5f));
            physics.SetAngularVelocity(grid, 0.4f);
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            var (gridPosition, gridRotation) = transform.GetWorldPositionRotation(grid);
            var (shieldPosition, shieldRotation) = transform.GetWorldPositionRotation(shield);
            Assert.That(Vector2.Distance(gridPosition, start), Is.GreaterThan(5f), "The hull should have flown.");
            Assert.That(shieldMoves, Is.GreaterThan(0), "A moving hull must carry its shield.");
            Assert.That(entities.GetComponent<TransformComponent>(shield).ParentUid, Is.EqualTo(map.MapUid),
                "The shield stays in the map broadphase.");
            Assert.That(Vector2.Distance(shieldPosition, gridPosition), Is.LessThan(0.011f));
            Assert.That(Math.Abs(Angle.ShortestDistance(shieldRotation, gridRotation).Theta), Is.LessThan(0.0002));

            // The edges keep a fat box in the broadphase (wg.shields.proxy_margin), so following the hull doesn't
            // reinsert them every tick, while the exact box still tracks the edge for rays.
            var edge = entities.GetComponent<FixturesComponent>(shield).Fixtures["wgShield0"];
            Assert.That(edge.ProxyCount, Is.GreaterThan(0), "The shield edge has no broadphase proxy.");
            var proxy = edge.Proxies[0];
            Assert.That(proxy.FatAABB.Width, Is.GreaterThan(proxy.AABB.Width + 1f),
                "A shield edge in flight should hold a fat box, not its exact one.");
            Assert.That(proxy.FatAABB.Encloses(proxy.AABB), "The exact box left its fat box.");
            transform.OnGlobalMoveEvent -= OnMove;
            physics.SetLinearVelocity(grid, Vector2.Zero);
            physics.SetAngularVelocity(grid, 0f);
            console.ExecuteCommand($"unshieldentity {grid}");
        });
        await pair.RunTicksSync(1);
        await pair.CleanReturnAsync();
    }
}
