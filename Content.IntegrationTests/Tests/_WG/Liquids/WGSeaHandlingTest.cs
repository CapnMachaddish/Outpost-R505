#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._CE.ZLevels.Core;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>A ship afloat on a planet's sea answers its helm, and stays put once it is docked to a pier.</summary>
[TestFixture]
[TestOf(typeof(CEZLevelsSystem))]
public sealed class WGSeaHandlingTest
{
    /// <summary>Water deep enough to float in lets a hull move under its own thrusters; a reef still holds it.</summary>
    [TestCase("WGSea", true)]
    [TestCase("WGSeaTrench", true)]
    [TestCase("WGSeaReef", false)]
    public async Task FloatingShipAnswersTheHelm(string tile, bool floats)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var levels = server.System<CEZLevelsSystem>();
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        await Flood(pair, layers[0], tile);

        // Its landing thrusters carry its weight, or it would have no thrust to spare for moving.
        var hull = await BuildLander(pair, entMan.GetComponent<MapComponent>(layers[0]).MapId, Vector2.Zero);
        var before = Vector2.Zero;
        await server.WaitAssertion(() =>
        {
            before = transform.GetWorldPosition(hull);
            Assert.That(entMan.GetComponent<TransformComponent>(hull).MapUid, Is.EqualTo(layers[0]), "Precondition: the hull is on the surface.");
            Assert.That(levels.HasGroundContact(hull), Is.True, "The helm must still read as down on the surface.");
            Assert.That(levels.GetGroundGrip(hull), floats ? Is.Zero : Is.GreaterThan(0.3f));
        });

        await HoldVertical(pair, hull, ShuttleButtons.StrafeRight);
        await RunWorldSeconds(pair, 5f);

        await server.WaitAssertion(() =>
        {
            var body = entMan.GetComponent<PhysicsComponent>(hull);
            var moved = (transform.GetWorldPosition(hull) - before).Length();
            Assert.That(moved, floats ? Is.GreaterThan(1f) : Is.LessThan(0.1f),
                $"Moved {moved} m on {tile}; velocity={body.LinearVelocity}, damping={body.LinearDamping}, status={body.BodyStatus}, mass={body.Mass}.");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>A pier is part of the planet's own ground, which can't be welded to, so the water keeps holding a docked ship.</summary>
    [Test]
    public async Task ShipDockedToAPierStaysPut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var docking = server.System<DockingSystem>();
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        await Flood(pair, ground, "WGSea");
        var hull = await BuildHull(pair, entMan.GetComponent<MapComponent>(ground).MapId);

        // The hull's port is on its left side; the pier's faces it from the tile outside.
        await LayTiles(pair, ground, new Vector2i(-4, 6), new Vector2i(-1, 8));
        Entity<DockingComponent> port = default;
        await server.WaitAssertion(() =>
        {
            var ours = Children(entMan, hull).Single(uid => entMan.HasComponent<DockingComponent>(uid));
            var pier = entMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(ground, new Vector2(-0.5f, 7.5f)));
            transform.SetLocalRotation(pier, entMan.GetComponent<TransformComponent>(ours).LocalRotation + Angle.FromDegrees(180));
            port = (ours, entMan.GetComponent<DockingComponent>(ours));
            Entity<DockingComponent> other = (pier, entMan.GetComponent<DockingComponent>(pier));
            Assert.That(docking.CanDock(port, other), Is.True, "Precondition: the two ports line up.");
            docking.Dock(port, other);
            Assert.That(port.Comp.Docked, Is.True);
        });
        await RunWorldSeconds(pair, 3f);

        var before = Vector2.Zero;
        await server.WaitPost(() =>
        {
            before = transform.GetWorldPosition(hull);
            physics.SetLinearVelocity(hull, new Vector2(1f, 0f));
        });
        await RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            var moved = (transform.GetWorldPosition(hull) - before).Length();
            Assert.That(moved, Is.LessThan(0.25f), $"A nudge pushed the docked ship {moved} m off its pier.");
            docking.Undock(port);
        });

        // Free again, it drifts as any other hull afloat does.
        await RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
            Assert.That(server.System<CEZLevelsSystem>().GetGroundGrip(hull), Is.LessThan(0.1f), "The water still holds an undocked ship."));

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>Turns the ground around the origin into one kind of tile.</summary>
    private static async Task Flood(TestPair pair, EntityUid ground, string tile)
    {
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            var water = new Tile(server.ResolveDependency<ITileDefinitionManager>()[tile].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -40; x <= 60; x++)
            for (var y = -40; y <= 60; y++)
            {
                tiles.Add((new Vector2i(x, y), water));
            }

            server.System<SharedMapSystem>().SetTiles(ground, server.EntMan.GetComponent<MapGridComponent>(ground), tiles);
        });
        await server.WaitRunTicks(1);
    }
}
