using System.Linq;
using System.Numerics;
using Content.Server.Worldgen.Components;
using Content.Server.Worldgen.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>New world chunks load over a few ticks, the loader's own first, and all of them.</summary>
[TestFixture]
[TestOf(typeof(WorldControllerSystem))]
public sealed class WGChunkLoadSpreadTest
{
    // 1024 m is nine chunks out, once the controller has added its margin.
    private const int Reach = 9;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestFarWorldLoader
  components:
  - type: WorldLoader
    radius: 1024
";

    [Test]
    public async Task NewChunksLoadNearestFirst()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        EntityUid map = default;
        await server.WaitPost(() =>
        {
            map = server.System<SharedMapSystem>().CreateMap(out var mapId);
            entMan.EnsureComponent<WorldControllerComponent>(map);
            entMan.SpawnEntity("WGTestFarWorldLoader", new MapCoordinates(new Vector2(64f, 64f), mapId));
        });

        var wanted = 0;
        for (var x = -Reach; x <= Reach; x++)
        {
            for (var y = -Reach; y <= Reach; y++)
            {
                if (x * x + y * y <= Reach * Reach)
                    wanted++;
            }
        }

        try
        {
            // The controller sweeps once a second.
            for (var i = 0; i < 60 && Loaded() == 0; i++)
            {
                await pair.RunTicksSync(1);
            }

            await server.WaitAssertion(() =>
            {
                var chunks = entMan.GetComponent<WorldControllerComponent>(map).Chunks;
                Assert.That(chunks.TryGetValue(Vector2i.Zero, out var own) && entMan.HasComponent<LoadedChunkComponent>(own),
                    "The loader's own chunk was not among the first.");
                Assert.That(Loaded(), Is.LessThan(wanted / 4), "The chunks all loaded on one tick.");
            });

            await pair.RunTicksSync(WorldControllerSystem.WGLoadTicks);
            await server.WaitAssertion(() =>
                Assert.That(Loaded(), Is.EqualTo(wanted), "Some chunks were left out, or took too long."));
        }
        finally
        {
            await server.WaitPost(() => entMan.DeleteEntity(map));
        }

        await pair.CleanReturnAsync();

        int Loaded()
        {
            var chunks = entMan.GetComponent<WorldControllerComponent>(map).Chunks;
            return chunks.Values.Count(uid => entMan.HasComponent<LoadedChunkComponent>(uid));
        }
    }
}
