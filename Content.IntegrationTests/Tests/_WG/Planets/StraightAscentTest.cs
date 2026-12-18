#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Flight;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._NF.Shuttles.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>#2304, #2364: a hull flown from the ground to the sector answers its helm, however it left the ground.</summary>
[TestFixture]
[TestOf(typeof(WGAirborneDampingSystem))]
public sealed class StraightAscentTest
{
    /// <summary>Seconds allowed for the climb from the ground to orbit.</summary>
    private const int ClimbTimeout = 120;

    /// <summary>Seconds allowed for the ten second hop out of orbit.</summary>
    private const int HopTimeout = 20;

    /// <summary>What a flight does besides climbing straight up and leaving orbit.</summary>
    [System.Flags]
    public enum Flight
    {
        Straight = 0,

        /// <summary>Thrusts and turns in orbit before leaving it.</summary>
        Steer = 1,

        /// <summary>Slides along the ground to a stop before lifting off, as a landing does.</summary>
        Slide = 2,

        /// <summary>Sets the helm to park before sliding and lifting off.</summary>
        Park = 4,

        /// <summary>The hull's origin tile is plating, which grips harder than floor.</summary>
        Plating = 8,
    }

    [TestCase(Flight.Straight)]
    [TestCase(Flight.Steer)]
    [TestCase(Flight.Slide)]
    [TestCase(Flight.Park | Flight.Slide)]
    [TestCase(Flight.Plating | Flight.Slide)]
    public async Task HullAnswersItsHelmAfterLeavingOrbit(Flight flight)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xforms = server.System<SharedTransformSystem>();

        await EnableFeature(pair);
        var (layers, planet, sector) = await BuildOwnedStack(pair);

        // The planet's gravity well would capture the test map's own grid, and the planet standing on it.
        await server.WaitPost(() =>
        {
            var floor = entMan.GetComponent<TransformComponent>(planet).ParentUid;
            if (floor == sector)
                return;

            xforms.SetCoordinates(planet, new EntityCoordinates(sector, Vector2.Zero));
            entMan.DeleteEntity(floor);
        });

        var ground = layers[0];
        var orbit = layers[^1];
        await LayTiles(pair, ground, new Vector2i(-6, -6), new Vector2i(44, 22));

        var hull = await BuildHull(pair, entMan.GetComponent<MapComponent>(ground).MapId);
        await AddLandingThrusters(pair, hull, 3);
        var pilot = await HoldVertical(pair, hull, ShuttleButtons.None);

        await server.WaitPost(() =>
        {
            if (flight.HasFlag(Flight.Plating))
            {
                var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
                server.System<SharedMapSystem>().SetTile(hull, entMan.GetComponent<MapGridComponent>(hull), Vector2i.Zero, new Tile(plating));
            }

            if (flight.HasFlag(Flight.Park))
            {
                server.System<ShuttleSystem>().SetInertiaDampening(hull,
                    entMan.GetComponent<PhysicsComponent>(hull),
                    entMan.GetComponent<ShuttleComponent>(hull),
                    entMan.GetComponent<TransformComponent>(hull),
                    InertiaDampeningMode.Anchor);
            }

            if (flight.HasFlag(Flight.Slide))
                physics.SetLinearVelocity(hull, new Vector2(3f, 0f), body: entMan.GetComponent<PhysicsComponent>(hull));
        });

        var trail = new List<string>();

        if (flight.HasFlag(Flight.Slide))
            await RunWorldSeconds(pair, 4f);

        await Note(pair, trail, "ground", hull);

        if (flight.HasFlag(Flight.Slide))
        {
            await server.WaitAssertion(() => Assert.That(entMan.GetComponent<PhysicsComponent>(hull).LinearVelocity, Is.EqualTo(Vector2.Zero),
                "Precondition: the hull comes to rest before it lifts off."));
        }

        await Hold(pair, pilot, ShuttleButtons.AscendZ);
        Assert.That(await RunUntilOn(pair, hull, orbit, ClimbTimeout), Is.True, "The hull never climbed to orbit.");

        if (flight.HasFlag(Flight.Steer))
        {
            await Hold(pair, pilot, ShuttleButtons.StrafeUp | ShuttleButtons.RotateLeft);
            await RunWorldSeconds(pair, 1f);
        }

        await Hold(pair, pilot, ShuttleButtons.None);
        await RunWorldSeconds(pair, 3f);
        await Note(pair, trail, "orbit", hull);

        await server.WaitAssertion(() =>
        {
            var console = FindShuttleConsole(entMan, hull);
            Assert.That(server.System<WGOrbitEntrySystem>().TryLeaveOrbit(console, out var reason), Is.True,
                $"Refused to leave orbit: {reason}");
        });

        Assert.That(await RunUntilOn(pair, hull, sector, HopTimeout), Is.True, "The hull never reached the sector.");
        await RunWorldSeconds(pair, 3f);
        await Note(pair, trail, "sector", hull);

        var start = Vector2.Zero;
        await server.WaitPost(() => start = xforms.GetWorldPosition(hull));

        await Hold(pair, pilot, ShuttleButtons.StrafeUp);
        await RunWorldSeconds(pair, 3f);
        await Note(pair, trail, "thrusting", hull);

        var moved = 0f;
        var facing = Angle.Zero;
        await server.WaitPost(() =>
        {
            moved = (xforms.GetWorldPosition(hull) - start).Length();
            facing = xforms.GetWorldRotation(hull);
        });

        await Hold(pair, pilot, ShuttleButtons.RotateLeft);
        await RunWorldSeconds(pair, 2f);

        var turned = 0d;
        await server.WaitPost(() => turned = System.Math.Abs((xforms.GetWorldRotation(hull) - facing).Reduced().Theta));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(moved, Is.GreaterThan(0.1f), $"The hull ignored its helm after leaving orbit. {string.Join(" | ", trail)}");
            Assert.That(turned, Is.GreaterThan(0.01d), $"The hull would not turn after leaving orbit. {string.Join(" | ", trail)}");
        }

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    private static async Task Hold(TestPair pair, EntityUid pilot, ShuttleButtons buttons)
    {
        await pair.Server.WaitPost(() => pair.Server.EntMan.GetComponent<PilotComponent>(pilot).HeldButtons = buttons);
    }

    /// <summary>Runs until the hull is on a map, or the seconds are up.</summary>
    private static async Task<bool> RunUntilOn(TestPair pair, EntityUid hull, EntityUid map, int seconds)
    {
        for (var second = 0; second < seconds; second++)
        {
            await RunWorldSeconds(pair, 1f);

            if (pair.Server.EntMan.GetComponent<TransformComponent>(hull).MapUid == map)
                return true;
        }

        return false;
    }

    /// <summary>Records what decides whether thrust moves the hull.</summary>
    private static async Task Note(TestPair pair, List<string> trail, string label, EntityUid hull)
    {
        await pair.Server.WaitPost(() =>
        {
            var body = pair.Server.EntMan.GetComponent<PhysicsComponent>(hull);
            trail.Add($"{label}: status={body.BodyStatus} awake={body.Awake} speed={body.LinearVelocity.Length():F3} "
                + $"damping={body.LinearDamping:F3}/{body.AngularDamping:F3}");
        });
    }
}
