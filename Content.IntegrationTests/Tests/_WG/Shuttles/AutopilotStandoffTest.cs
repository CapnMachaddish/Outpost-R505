#nullable enable
using System.Numerics;
using Content.Server._Mono.NPC.HTN;
using Content.Server.NPC.HTN;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>Report 2633: a helm's autopilot sent to a point on another ship flew into it and called that arriving.</summary>
[TestFixture]
[TestOf(typeof(ShipSteeringSystem))]
public sealed class AutopilotStandoffTest
{
    private const int WreckSize = 100;

    /// <summary>Beside the wreck is arrived though its middle is still far off; well short of it is not.</summary>
    [TestCase(30f, true)]
    [TestCase(120f, false)]
    public async Task AHelmStopsBesideTheShipItWasSentTo(float gap, bool arrived)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() => entMan.DeleteEntity(map.Grid));

        var hull = await BuildHull(pair, map.MapId);
        var wreck = await BuildDebris(pair, map.MapId, WreckSize, new Vector2(1000f, 0f));
        var helm = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            var box = entMan.GetComponent<MapGridComponent>(hull).LocalAABB;
            var radius = box.Size.Length() / 2f;
            var beside = new Vector2(1000f - gap - radius, WreckSize / 2f) - box.Center;
            server.System<SharedTransformSystem>().SetWorldPositionRotation(hull, beside, Angle.Zero);
            server.System<SharedPhysicsSystem>().SetLinearVelocity(hull, Vector2.Zero);

            // Steered directly, so the planner neither sleeps nor ends the trip for its own reasons.
            helm = FindShuttleConsole(entMan, hull);
            // A point on the map, as the console stores what its pilot clicked.
            var transform = server.System<SharedTransformSystem>();
            var middle = transform.ToMapCoordinates(new EntityCoordinates(wreck, new Vector2(WreckSize / 2f)));
            var target = transform.ToCoordinates(middle);
            Assert.That(target.EntityId, Is.Not.EqualTo(wreck));
            var steerer = server.System<ShipSteeringSystem>().Steer(helm, target);
            Assert.That(steerer, Is.Not.Null);
            // How near AutopilotMoveCompound goes.
            steerer!.Range = 40f;
            entMan.GetComponent<HTNComponent>(helm).Enabled = false;
        });

        await server.WaitRunTicks(4);

        await server.WaitAssertion(() =>
        {
            var status = entMan.GetComponent<ShipSteererComponent>(helm).Status;
            Assert.That(status, Is.EqualTo(arrived ? ShipSteeringStatus.InRange : ShipSteeringStatus.Moving));
        });

        await pair.CleanReturnAsync();
    }
}
