using Content.Shared._Mono;
using Content.Shared.Damage.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>A protected grid leaves its cobwebs and wooden barricades breakable.</summary>
[TestFixture]
public sealed class WGGridGodModeTest
{
    [Test]
    public async Task CobwebsAndBarricadesCanBeBroken()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var grid = map.Grid.Owner;
            var wall = entMan.SpawnAttachedTo("WallSolid", map.GridCoords);
            var loose = new[] { "Cobweb1", "Cobweb2", "Barricade", "BarricadeBlock", "BarricadeDirectional" };
            var spawned = new EntityUid[loose.Length];
            for (var i = 0; i < loose.Length; i++)
                spawned[i] = entMan.SpawnAttachedTo(loose[i], map.GridCoords);

            entMan.AddComponent<GridGodModeComponent>(grid);
            // The protection starts on map init, which a grid made in code never gets by itself.
            entMan.RunMapInit(grid, entMan.GetComponent<MetaDataComponent>(grid));
            Assert.That(entMan.HasComponent<GodmodeComponent>(wall), Is.True, "The grid protects nothing.");
            for (var i = 0; i < loose.Length; i++)
                Assert.That(entMan.HasComponent<GodmodeComponent>(spawned[i]), Is.False, $"{loose[i]} can't be broken.");

            entMan.RemoveComponent<GridGodModeComponent>(grid);
        });
        await pair.CleanReturnAsync();
    }
}
