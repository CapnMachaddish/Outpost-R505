using Content.Server._WG.Rests;
using Content.Server._WG.RoundSetup;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

/// <summary>A crash start never comes down on a world in a pocket behind a rift.</summary>
[TestFixture]
[TestOf(typeof(WGCrashScenarioSystem))]
public sealed class CrashPocketTest
{
    [Test]
    public async Task PocketWorldsAreNeverCrashedOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var crash = entMan.System<WGCrashScenarioSystem>();
            var world = entMan.SpawnEntity(null, map.MapCoords);
            Assert.That(crash.CanCrashOn(world), Is.True, "a world in the open sector can't be crashed on.");
            entMan.EnsureComponent<WGPocketComponent>(map.MapUid);
            Assert.That(crash.CanCrashOn(world), Is.False, "a world in a pocket can be crashed on.");
            entMan.RemoveComponent<WGPocketComponent>(map.MapUid);
            entMan.DeleteEntity(world);
        });

        await pair.CleanReturnAsync();
    }
}
