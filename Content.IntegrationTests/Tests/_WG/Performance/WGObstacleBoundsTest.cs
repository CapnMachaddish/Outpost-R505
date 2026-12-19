#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._Mono.NPC.HTN;
using Content.Server.Physics.Controllers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>An NPC ship dodges a hull by where its tiles are, however it is turned and however far off its grid's origin is.</summary>
[TestFixture]
[TestOf(typeof(ShipSteeringSystem))]
public sealed class WGObstacleBoundsTest
{
    private const float Ahead = 100f;

    /// <param name="inTheWay">
    /// Whether the hull's tiles are in the ship's way, with its origin further out, or clear of it, with its origin near
    /// the ship's line. A box stretched to the origin gets both wrong.
    /// </param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task AShipDodgesTheHullAndNotItsOrigin(bool inTheWay)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        var plating = map.Tile.Tile;
        await server.WaitPost(() => entMan.DeleteEntity(map.Grid));

        var ship = await BuildHull(pair, map.MapId);
        var hull = EntityUid.Invalid;
        MapGridComponent Grid(EntityUid uid) => entMan.GetComponent<MapGridComponent>(uid);

        await server.WaitPost(() =>
        {
            // 40 by 10 tiles, starting 40 tiles from the origin.
            hull = maps.CreateGridEntity(map.MapId).Owner;
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 40; x < 80; x++)
            for (var y = 0; y < 10; y++)
                tiles.Add((new Vector2i(x, y), plating));
            maps.SetTiles(hull, Grid(hull), tiles);
            xforms.SetWorldPosition(hull, new Vector2(500f, 500f));
        });
        await server.WaitRunTicks(30);

        var pilot = EntityUid.Invalid;
        var middle = Vector2.Zero;
        await server.WaitPost(() =>
        {
            pilot = entMan.SpawnAttachedTo(null, new EntityCoordinates(ship, new Vector2(3.5f, 3.5f)));
            var reach = Grid(hull).LocalAABB.Size.Length() / 2f
                        + Grid(ship).LocalAABB.Size.Length() / 2f
                        + new ShipSteererComponent().EvasionBuffer;

            // Turned so the origin lies to the side of the tiles: away from the ship's line, or back across it.
            var turn = Angle.FromDegrees(inTheWay ? -100 : 100);
            middle = new Vector2(Ahead, reach * (inTheWay ? 0.7f : 1.3f));
            xforms.SetWorldPositionRotation(hull, middle - turn.RotateVec(Grid(hull).LocalAABB.Center), turn);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var found = Vector2.Transform(Grid(hull).LocalAABB.Center, xforms.GetWorldMatrix(hull));
            Assert.That((found - middle).Length(), Is.LessThan(1f), "Precondition: the hull is where it was put.");

            var physics = server.System<SharedPhysicsSystem>();
            xforms.SetWorldPositionRotation(ship, Vector2.Zero, Angle.Zero);
            physics.SetAngularVelocity(ship, 0f);
            physics.SetLinearVelocity(ship, new Vector2(20f, 0f));
            Assert.That(entMan.GetComponent<PhysicsComponent>(ship).LinearVelocity.X, Is.GreaterThan(15f), "Precondition: the ship flies.");

            server.System<ShipSteeringSystem>().Steer(pilot, new EntityCoordinates(map.MapUid, new Vector2(2000f, 0f)));
            var steering = entMan.GetComponent<ShipSteererComponent>(pilot);

            Vector2 Turn(bool avoid)
            {
                steering.AvoidCollisions = avoid;
                steering.WGLastInput = null;
                steering.WGScanWait = 0;
                var ev = new GetShuttleInputsEvent(1f / 30f, ship);
                entMan.EventBus.RaiseLocalEvent(pilot, ref ev);
                Assert.That(ev.Input, Is.Not.Null, "The pilot gave no input.");
                return ev.Input!.Value.Strafe;
            }

            var straight = Turn(false);
            Assert.That(straight.Length(), Is.GreaterThan(0.1f), "Precondition: the ship has thrust.");
            var change = (Turn(true) - straight).Length();
            Assert.That(change, inTheWay ? Is.GreaterThan(0.1f) : Is.LessThan(0.01f),
                inTheWay ? "The ship flew on at a hull in its way." : "The ship dodged a hull that was clear of it.");
        });

        await pair.CleanReturnAsync();
    }
}
