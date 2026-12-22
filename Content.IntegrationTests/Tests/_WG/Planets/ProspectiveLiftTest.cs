#nullable enable
using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server._WG.Planets.Flight;
using Content.Shared._WG.Planets;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>The lift the map quotes a ship far from a planet is the lift the same ship has once it is over it.</summary>
[TestFixture]
[TestOf(typeof(WGConsoleLiftSystem))]
public sealed class ProspectiveLiftTest
{
    private const float Gravity = 2f;

    [Test]
    public async Task LiftReadFromSpaceMatchesLiftOverThePlanet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await EnableFeature(pair);
        var space = await pair.CreateTestMap();
        var layers = await BuildStandalone(pair);

        try
        {
            var mapId = MapId.Nullspace;
            await server.WaitPost(() =>
            {
                em.GetComponent<WGPlanetLayerComponent>(layers[0]).Gravity = Gravity;
                mapId = em.GetComponent<MapComponent>(layers[0]).MapId;
            });
            var distant = await BuildLander(pair, space.MapId, new Vector2(60f, 0f));
            var landed = await BuildLander(pair, mapId);

            await server.WaitAssertion(() =>
            {
                var levels = server.System<CEZLevelsSystem>();
                Assert.That(levels.WgTryGetLiftRatio(landed, out var actual), Is.True);
                Assert.That(actual, Is.GreaterThan(0f), "A lander with no lift can't test the reading.");
                Assert.That(levels.WgTryGetLiftRatio(distant, out _), Is.False, "Out in space the flight panel has no lift to show.");

                var console = FindShuttleConsole(em, distant);
                server.System<WGConsoleLiftSystem>().Refresh(console);
                var quoted = em.GetComponent<WGConsoleLiftComponent>(console).LiftAtOneGee / Gravity;
                Assert.That(quoted, Is.EqualTo(actual).Within(0.02f));

                em.DeleteEntity(distant);
            });
        }
        finally
        {
            await Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }
}
