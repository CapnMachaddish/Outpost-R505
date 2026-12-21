using Content.Server._WG.Rests;
using Content.Server._WG.RoundSetup;
using Content.Shared._WG.Planets;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

/// <summary>Crashlanded excludes Aerumna and worlds in pockets behind rifts.</summary>
[TestFixture]
[TestOf(typeof(WGCrashScenarioSystem))]
public sealed class CrashPocketTest
{
    [Test]
    public async Task CrashlandedExcludesAerumnaAndPocketWorlds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var crash = entMan.System<WGCrashScenarioSystem>();
            var world = entMan.Spawn(null, map.MapCoords);
            var planet = entMan.EnsureComponent<WGSectorPlanetComponent>(world);
            planet.Surface = "WGSurfaceAerumna";
            Assert.That(crash.CanCrashOn(world), Is.False, "Aerumna is excluded even in open space.");
            planet.Surface = "WGSurfaceMerak";
            Assert.That(crash.CanCrashOn(world), Is.True, "Merak is eligible in open space.");
            entMan.EnsureComponent<WGPocketComponent>(map.MapUid);
            Assert.That(crash.CanCrashOn(world), Is.False, "a world in a pocket can be crashed on.");
            entMan.RemoveComponent<WGPocketComponent>(map.MapUid);
            entMan.DeleteEntity(world);
        });

        await pair.CleanReturnAsync();
    }
}
