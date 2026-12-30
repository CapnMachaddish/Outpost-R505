#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Shared.Examine;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// Open windows are range-checked on several threads, and some of those checks look for walls in the way. That used to update
/// the shared tree of walls from all of them at once, which could leave a loop in it and stop the server for good.
/// </summary>
[TestFixture]
[TestOf(typeof(ExamineSystemShared))]
public sealed class ParallelSightTest
{
    private const int Walls = 300;
    private const int Rounds = 40;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestParallelSightWall
  components:
  - type: Occluder
";

    [Test]
    public async Task SightChecksOnSeveralThreadsLeaveTheTreeWhole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var examine = entMan.System<ExamineSystemShared>();
        var occluders = entMan.System<OccluderSystem>();
        var transform = entMan.System<SharedTransformSystem>();

        await server.WaitAssertion(() =>
        {
            // In space, away from the test grid.
            var walls = new List<EntityUid>();
            for (var i = 0; i < Walls; i++)
            {
                walls.Add(entMan.Spawn("WGTestParallelSightWall", Spot(map.MapId, i, 0)));
            }

            for (var round = 1; round <= Rounds; round++)
            {
                for (var i = 0; i < Walls; i++)
                {
                    transform.SetMapCoordinates(walls[i], Spot(map.MapId, i, round));
                }

                var work = Task.Run(() => Parallel.For(0, 32, i => examine.InRangeUnOccluded(
                    new MapCoordinates(500, 500 + i, map.MapId),
                    new MapCoordinates(530, 500 + i, map.MapId),
                    50f,
                    null)));
                Assert.That(work.Wait(TimeSpan.FromSeconds(30)), $"The sight checks of round {round} never ended.");

                var found = occluders.QueryAabb(map.MapId, Box2.CenteredAround(new Vector2(520, 520), new Vector2(400, 400)));
                Assert.That(found, Has.Count.EqualTo(Walls), $"Walls went missing from the tree in round {round}.");
            }

            foreach (var wall in walls)
            {
                entMan.DeleteEntity(wall);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Another place for every wall each round, so that all of them wait for the tree to be updated.</summary>
    private static MapCoordinates Spot(MapId map, int wall, int round)
    {
        return new MapCoordinates(500 + (wall * 7 + round * 11) % 40, 500 + (wall * 3 + round * 17) % 37, map);
    }
}
