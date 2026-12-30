#nullable enable
using System.Numerics;
using Content.Shared._WG.GridMomentum;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.GridMomentum;

/// <summary>A mob that floats off a moving grid keeps the grid's momentum.</summary>
[TestFixture]
[TestOf(typeof(SharedMoverController))]
public sealed class WGGridMomentumTest
{
    [Test]
    public async Task MobThatFloatsOffAMovingGridKeepsItsMomentum()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var shipVelocity = new Vector2(6f, 0f);

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            var body = entMan.GetComponent<PhysicsComponent>(grid);
            physics.SetBodyType(grid, BodyType.Dynamic, body: body);
            physics.SetLinearDamping(grid, body, 0f);
            physics.SetAngularDamping(grid, body, 0f);
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            physics.SetLinearVelocity(grid, shipVelocity, body: body);
        });

        // Aboard for a moment, then off the edge into space, as stepping off would put it.
        await HoldShip(server, physics, grid, shipVelocity, 10);
        await server.WaitPost(() =>
        {
            var origin = xforms.GetWorldPosition(grid);
            xforms.SetMapCoordinates(mob, new MapCoordinates(origin + new Vector2(2.5f, 0.5f), map.MapId));
        });
        await HoldShip(server, physics, grid, shipVelocity, 60);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(mob).GridUid, Is.Null, "The mob must float off the grid.");
            var mobVelocity = entMan.GetComponent<PhysicsComponent>(mob).LinearVelocity;
            Assert.That((mobVelocity - shipVelocity).Length(), Is.LessThan(0.1f),
                $"A mob off a moving grid must keep drifting with it, not brake against the map; it moves at {mobVelocity}.");
        });

        // The ship turns back and leaves the mob behind: on its own, the mob stops being driven at the ship's old speed.
        await HoldShip(server, physics, grid, -shipVelocity, 40);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGGridMomentumComponent>(mob).Frame, Is.EqualTo(Vector2.Zero),
                "A mob far from the grid it left still carries that grid's velocity.");
        });

        // It bumps into something that stops it, and nothing drives it back up to speed.
        await server.WaitPost(() => physics.SetLinearVelocity(mob, Vector2.Zero));
        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            var mobVelocity = entMan.GetComponent<PhysicsComponent>(mob).LinearVelocity;
            Assert.That(mobVelocity.Length(), Is.LessThan(0.1f), $"A stopped mob was driven back up to {mobVelocity}.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship that sets off past a mob floating in space doesn't drag it along.</summary>
    [Test]
    public async Task PassingShipDoesNotDragAFloatingMob()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var shipVelocity = new Vector2(20f, 0f);

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            var body = entMan.GetComponent<PhysicsComponent>(grid);
            physics.SetBodyType(grid, BodyType.Dynamic, body: body);
            physics.SetLinearDamping(grid, body, 0f);
            physics.SetAngularDamping(grid, body, 0f);
            var origin = xforms.GetWorldPosition(grid);
            mob = entMan.Spawn("MobHuman", new MapCoordinates(origin + new Vector2(0.5f, 2.5f), map.MapId));
        });

        await HoldShip(server, physics, grid, shipVelocity, 30);

        await server.WaitAssertion(() =>
        {
            var mobVelocity = entMan.GetComponent<PhysicsComponent>(mob).LinearVelocity;
            Assert.That(mobVelocity.Length(), Is.LessThan(0.5f), $"The ship dragged the floating mob up to {mobVelocity}.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A deleted grid is dropped from every mob that stood on it or floated off it, so it is never networked.</summary>
    [Test]
    public async Task DeletedGridIsForgotten()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var xforms = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;

        EntityUid floater = default;
        EntityUid stander = default;
        await server.WaitPost(() =>
            floater = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f))));
        await server.WaitRunTicks(5);

        // One mob floats off beside the grid and still remembers it as the grid it left; another takes its place.
        await server.WaitPost(() =>
        {
            var origin = xforms.GetWorldPosition(grid);
            xforms.SetMapCoordinates(floater, new MapCoordinates(origin + new Vector2(2.5f, 0.5f), map.MapId));
            stander = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGGridMomentumComponent>(floater).Left, Is.EqualTo(grid),
                "The floating mob must remember the grid it left.");
            Assert.That(entMan.GetComponent<WGGridMomentumComponent>(stander).Grid, Is.EqualTo(grid),
                "The standing mob must remember the grid under it.");

            // The other steps off in the same tick the grid goes, before its mover can notice.
            var origin = xforms.GetWorldPosition(grid);
            xforms.SetMapCoordinates(stander, new MapCoordinates(origin + new Vector2(0.5f, 2.5f), map.MapId));
            entMan.DeleteEntity(grid);

            foreach (var mob in new[] { floater, stander })
            {
                var momentum = entMan.GetComponent<WGGridMomentumComponent>(mob);
                Assert.That(momentum.Grid, Is.Null, "A mob still references a deleted grid as the one under it.");
                Assert.That(momentum.Left, Is.Null, "A mob still references a deleted grid as the one it left.");
                Assert.That(momentum.Frame, Is.EqualTo(Vector2.Zero), "A mob still carries a deleted grid's velocity.");
            }
        });

        // Send the cleared state to the client; a stale uid would log a resolve error here.
        await pair.RunTicksSync(10);

        await pair.CleanReturnAsync();
    }

    /// <summary>A mob keeps the speed of the ship it left while the ship still roughly does that speed, and lets go once it doesn't.</summary>
    [TestCase(6f, 0f, true)]
    [TestCase(9f, 0f, true)]
    [TestCase(4f, 0f, true)]
    [TestCase(0f, 0f, false)]
    [TestCase(2f, 0f, false)]
    [TestCase(0f, 6f, false)]
    [TestCase(-6f, 0f, false)]
    public async Task ShipThatStopsOrTurnsLosesItsHold(float x, float y, bool kept)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var shipVelocity = new Vector2(6f, 0f);
        var mob = await FloatOff(server, map, new Vector2(2.5f, 0.5f), shipVelocity);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(mob).GridUid, Is.Null, "Precondition: the mob floats off the grid.");
            Assert.That((entMan.GetComponent<WGGridMomentumComponent>(mob).Frame - shipVelocity).Length(), Is.LessThan(0.1f),
                "Precondition: the mob carries the ship's speed.");
        });

        await HoldShip(server, physics, grid, new Vector2(x, y), 5);
        await server.WaitAssertion(() =>
        {
            var momentum = entMan.GetComponent<WGGridMomentumComponent>(mob);
            Assert.That(momentum.Left, Is.EqualTo(grid), "Precondition: the mob is still beside the ship.");
            Assert.That(momentum.Frame, kept ? Is.Not.EqualTo(Vector2.Zero) : Is.EqualTo(Vector2.Zero));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A mob that floated off in a breach isn't held against the wall in front of it once the ship has stopped.</summary>
    [Test]
    public async Task StoppedShipDoesNotPinAMobToItsWall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;

        // Deck, two tiles of open space, then a wall ahead in the direction of flight.
        await server.WaitPost(() =>
        {
            foreach (var tile in new[] { new Vector2i(0, 1), new Vector2i(1, 1), new Vector2i(2, 1), new Vector2i(3, 1), new Vector2i(4, 1), new Vector2i(4, 0), new Vector2i(4, -1) })
                maps.SetTile(grid, map.Grid.Comp, tile, map.Tile.Tile);
            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, new Vector2(4.5f, 0.5f)));
        });
        var mob = await FloatOff(server, map, new Vector2(2.5f, 0.5f), new Vector2(6f, 0f));
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<WGGridMomentumComponent>(mob).Frame.X, Is.GreaterThan(5f), "Precondition: the mob carries the ship's speed."));
        await HoldShip(server, physics, grid, Vector2.Zero, 30);

        // Holding the key to get away from the wall.
        var start = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(mob).GridUid, Is.Null, "Precondition: the mob floats in the breach.");
            xforms.SetMapCoordinates(mob, new MapCoordinates(xforms.GetWorldPosition(grid) + new Vector2(3.5f, 0.5f), map.MapId));
            start = xforms.GetWorldPosition(mob).X;
            physics.SetLinearVelocity(mob, Vector2.Zero);
            entMan.GetComponent<InputMoverComponent>(mob).HeldMoveButtons = MoveButtons.Left;
        });
        await HoldShip(server, physics, grid, Vector2.Zero, 120);
        await server.WaitAssertion(() =>
        {
            var moved = start - xforms.GetWorldPosition(mob).X;
            Assert.That(moved, Is.GreaterThan(0.2f),
                $"The mob can't get off the wall: it got {moved} m away and moves at {entMan.GetComponent<PhysicsComponent>(mob).LinearVelocity}.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Gets a ship moving with a mob aboard, then puts the mob at a spot on the grid that has no floor.</summary>
    private static async Task<EntityUid> FloatOff(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server,
        TestMapData map, Vector2 spot, Vector2 velocity)
    {
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var grid = map.Grid.Owner;
        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            var body = entMan.GetComponent<PhysicsComponent>(grid);
            physics.SetBodyType(grid, BodyType.Dynamic, body: body);
            physics.SetLinearDamping(grid, body, 0f);
            physics.SetAngularDamping(grid, body, 0f);
            physics.SetFixedRotation(grid, true, body: body);
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
        });
        await HoldShip(server, physics, grid, velocity, 10);
        await server.WaitPost(() =>
        {
            xforms.SetMapCoordinates(mob, new MapCoordinates(xforms.GetWorldPosition(grid) + spot, map.MapId));
            physics.SetLinearVelocity(mob, velocity);
        });
        await HoldShip(server, physics, grid, velocity, 2);
        return mob;
    }
    /// <summary>Holds the ship's speed against any passive braking, as thrust would, for some ticks.</summary>
    private static async Task HoldShip(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server,
        SharedPhysicsSystem physics, EntityUid grid, Vector2 velocity, int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            await server.WaitPost(() => physics.SetLinearVelocity(grid, velocity));
            await server.WaitRunTicks(1);
        }
    }
}
