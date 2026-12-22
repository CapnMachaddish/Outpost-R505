#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.Wolfmed.Medical;
using Content.Shared.Medical.SuitSensor;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>The crew monitor measures to sensors on its own map, and gives none to a sensor with no position.</summary>
[TestFixture]
[TestOf(typeof(WolfmedCrewTrackingSystem))]
public sealed class WolfmedCrewTrackingTest : WolfmedGameTest
{
    [Test]
    public async Task DistancesTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var monitor = SEntMan.SpawnAttachedTo(null, map.GridCoords);
            var near = Sensor(SEntMan.SpawnAttachedTo(null, map.GridCoords.Offset(new Vector2(3f, 4f))), true);
            var silent = Sensor(SEntMan.SpawnAttachedTo(null, map.GridCoords), false);

            var distances = SEntMan.System<WolfmedCrewTrackingSystem>()
                .GetDistances(monitor, new List<SuitSensorStatus> { near, silent });

            Assert.Multiple(() =>
            {
                Assert.That(distances, Has.Count.EqualTo(1));
                Assert.That(distances[near.SuitSensorUid], Is.EqualTo(5f).Within(0.01f));
            });
        });
    }

    private SuitSensorStatus Sensor(EntityUid uid, bool position)
    {
        return new SuitSensorStatus(SEntMan.GetNetEntity(uid), "Test", "Test", "JobIconNoId", new List<string>(), "Test")
        {
            Coordinates = position ? SEntMan.GetNetCoordinates(SEntMan.GetComponent<TransformComponent>(uid).Coordinates) : null,
        };
    }
}
