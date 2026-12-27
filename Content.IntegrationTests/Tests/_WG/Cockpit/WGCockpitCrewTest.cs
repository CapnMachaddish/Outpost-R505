#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.Cockpit;
using Content.Server.Medical.CrewMonitoring;
using Content.Shared.Medical.SuitSensor;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cockpit;

/// <summary>The crew page lists only people with coordinates on, the dead first, and marks only those on the ship's map.</summary>
[TestFixture]
[TestOf(typeof(WGCockpitCrewSystem))]
public sealed class WGCockpitCrewTest
{
    [Test]
    public async Task ListsPeopleWithCoordinates()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var elsewhere = em.System<SharedMapSystem>().CreateMap(out _);
            var uid = em.SpawnAttachedTo(null, map.GridCoords);
            var monitor = em.AddComponent<CrewMonitoringConsoleComponent>(uid);

            SuitSensorStatus Person(string name, bool alive, EntityUid? on, float x)
            {
                return new SuitSensorStatus(NetEntity.Invalid, name, "Job", "JobIconUnknown", new List<string>(), "Here")
                {
                    IsAlive = alive,
                    Coordinates = on is { } at ? em.GetNetCoordinates(new EntityCoordinates(at, new Vector2(x, 0f))) : null,
                };
            }

#pragma warning disable RA0002
            monitor.ConnectedSensors = new Dictionary<string, SuitSensorStatus>
            {
                ["a"] = Person("Near", true, map.MapUid, 100f),
                ["b"] = Person("Dead", false, map.MapUid, 900f),
                ["c"] = Person("Hidden", true, null, 0f),
                ["d"] = Person("Away", true, elsewhere, 5f),
            };
#pragma warning restore RA0002

            var crew = em.System<WGCockpitCrewSystem>().Crew(map.Grid.Owner, monitor);
            Assert.That(crew.ConvertAll(person => person.Name), Is.EqualTo(new[] { "Dead", "Near", "Away" }));
            Assert.That(crew[1].Position, Is.EqualTo(new Vector2(100f, 0f)));
            Assert.That(crew[2].Position, Is.Null, "A waypoint can't be set on another map.");
        });

        await pair.CleanReturnAsync();
    }
}
