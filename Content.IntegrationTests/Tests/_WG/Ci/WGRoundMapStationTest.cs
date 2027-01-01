using Content.Server.GameTicking;
using Content.Server.Station.Components;
using Content.Shared.Maps;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Ci;

/// <summary>A map that CI starts a round on gives that round a station players can spawn on.</summary>
[TestFixture]
public sealed class WGRoundMapStationTest
{
    /// <summary>The map renderer workflow starts a round on Dev, and job assignment asserts that the round has a station.</summary>
    [TestCase("Dev")]
    public async Task RoundMapHasSpawnableStation(string map)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var maps = server.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            server.System<GameTicker>().LoadGameMap(server.ProtoMan.Index<GameMapPrototype>(map), out var mapId);

            var spawnable = 0;
            foreach (var grid in maps.GetAllGrids(mapId))
            {
                if (entities.TryGetComponent<StationMemberComponent>(grid.Owner, out var member) &&
                    entities.HasComponent<StationJobsComponent>(member.Station) &&
                    entities.HasComponent<StationSpawningComponent>(member.Station))
                    spawnable++;
            }

            maps.DeleteMap(mapId);
            Assert.That(spawnable, Is.GreaterThan(0), $"No grid of {map} became a station that players can spawn on.");
        });

        await pair.CleanReturnAsync();
    }
}
