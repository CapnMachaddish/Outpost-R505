#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.NPC.HTN;
using Content.Server.NPC.HTN;
using Content.Server.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>
/// Report 2159: a helm's autopilot with every way blocked stops the ship and switches off, where it used to keep
/// thrusting the least bad way. Any other pilot still flies on.
/// </summary>
[TestFixture]
[TestOf(typeof(ShipSteeringSystem))]
public sealed class AutopilotNoPathTest
{
    /// <summary>Where the ring of wreckage sits round the ship: near enough to block every way, clear of the hull.</summary>
    private const float RingRadius = 32f;

    private const int WreckSize = 20;

    [TestCase(true, true, true)]
    [TestCase(true, false, false)]
    [TestCase(false, true, false)]
    public async Task OnlyABoxedInHelmGivesUp(bool helm, bool boxedIn, bool givesUp)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() => entMan.DeleteEntity(map.Grid));

        var hull = await BuildHull(pair, map.MapId);
        var centre = new Vector2(7.5f, 7.5f);
        if (boxedIn)
        {
            for (var i = 0; i < 8; i++)
            {
                var spot = centre + Angle.FromDegrees(45 * i).ToVec() * RingRadius - new Vector2(WreckSize / 2f);
                await BuildDebris(pair, map.MapId, WreckSize, spot);
            }
        }

        var pilot = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            var console = FindShuttleConsole(entMan, hull);
            pilot = helm ? console : entMan.SpawnAttachedTo(null, new EntityCoordinates(hull, new Vector2(3.5f, 3.5f)));

            // Steered directly, so the planner neither sleeps nor ends the trip for its own reasons.
            var target = new EntityCoordinates(map.MapUid, new Vector2(2000f, 0f));
            Assert.That(server.System<ShipSteeringSystem>().Steer(pilot, target), Is.Not.Null);
            if (helm)
                entMan.GetComponent<HTNComponent>(console).Enabled = false;
        });

        await server.WaitRunTicks(pair.SecondsToTicks(helm && boxedIn ? 12f : 5f));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ShipSteererComponent>(pilot), Is.Not.EqualTo(givesUp),
                givesUp ? "The autopilot kept flying with every way blocked." : "The pilot gave up.");
            if (givesUp)
                Assert.That(entMan.GetComponent<PhysicsComponent>(hull).LinearVelocity.Length(), Is.LessThan(1f), "The ship was let go still moving.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// One big wreck straight ahead never blocks the way back, so the ship would dodge it for good. Held where it is, as
    /// that leaves it, the helm gives up; with nothing in the way it takes its time and flies on.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task AHelmKeptFromItsDestinationGivesUp(bool obstacle)
    {
        const int size = 60;

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() => entMan.DeleteEntity(map.Grid));

        var hull = await BuildHull(pair, map.MapId);
        if (obstacle)
            await BuildDebris(pair, map.MapId, size, new Vector2(30f, -size / 2f));

        var helm = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            helm = FindShuttleConsole(entMan, hull);
            var target = new EntityCoordinates(map.MapUid, new Vector2(700f, 0f));
            Assert.That(server.System<ShipSteeringSystem>().Steer(helm, target), Is.Not.Null);
            entMan.GetComponent<HTNComponent>(helm).Enabled = false;
        });

        var xforms = server.System<SharedTransformSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var steering = true;
        var start = server.Timing.CurTime;
        var flown = TimeSpan.Zero;
        while (steering && flown < TimeSpan.FromSeconds(35))
        {
            await server.WaitRunTicks(3);
            await server.WaitPost(() =>
            {
                steering = entMan.HasComponent<ShipSteererComponent>(helm);
                flown = server.Timing.CurTime - start;
                physics.SetLinearVelocity(hull, Vector2.Zero);
                physics.SetAngularVelocity(hull, 0f);
                xforms.SetWorldPositionRotation(hull, Vector2.Zero, Angle.Zero);
            });
        }

        Assert.That(steering, Is.Not.EqualTo(obstacle), obstacle ? "The helm never gave up." : "A slow ship with a clear way was stopped.");
        if (obstacle)
            Assert.That(flown.TotalSeconds, Is.GreaterThan(20), "One thing ahead was taken for every way being blocked.");

        await pair.CleanReturnAsync();
    }
}
