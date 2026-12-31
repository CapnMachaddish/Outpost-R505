#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC.Pathfinding;
using Content.Server.NPC.Systems;
using Content.Shared.NPC;
using Content.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>The path search still finds the shortest way, and steering still pulls an NPC the way it is headed.</summary>
[TestFixture]
[TestOf(typeof(PathfindingSystem))]
[TestOf(typeof(NPCSteeringSystem))]
public sealed class WGPathSearchTest
{
    private const int Width = 32;
    private const int Height = 16;
    private const int Searches = 24;

    [Test]
    public async Task PathsAreAsShortAsAFullSearchFinds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var random = new System.Random(7);
        var open = new List<Vector2i>();

        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var plating = server.Resolve<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = 0; x < Width; x++)
            for (var y = 0; y < Height; y++)
            {
                maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), new Tile(plating));
                if (random.Next(4) == 0)
                    server.EntMan.SpawnAttachedTo("WallSolid", At(x, y));
                else
                    open.Add(new Vector2i(x, y));
            }
        });
        await server.WaitRunTicks(30);

        var pathfinding = server.System<PathfindingSystem>();
        var searches = new List<(PathPoly Start, PathPoly End, Task<PathResultEvent> Task)>();
        await server.WaitPost(() =>
        {
            for (var i = 0; i < Searches; i++)
            {
                var (from, to) = (open[random.Next(open.Count)], open[random.Next(open.Count)]);
                if (pathfinding.GetPoly(At(from.X, from.Y)) is not { } start || pathfinding.GetPoly(At(to.X, to.Y)) is not { } end || start == end)
                    continue;

                searches.Add((start, end, pathfinding.GetPath(start.Coordinates, end.Coordinates, 0f,
                    (int) CollisionGroup.MobLayer, (int) CollisionGroup.MobMask, CancellationToken.None)));
            }
        });
        await server.WaitRunTicks(30);
        Assert.That(searches.All(search => search.Task.IsCompletedSuccessfully), Is.True, "A search never finished.");
        var results = await Task.WhenAll(searches.Select(search => search.Task));

        await server.WaitAssertion(() =>
        {
            var found = 0;
            foreach (var ((start, end, _), result) in searches.Zip(results))
            {
                var shortest = FullSearch(pathfinding, start, end);
                Assert.That(result.Result, Is.EqualTo(shortest == null ? PathResult.NoPath : PathResult.Path),
                    $"From {start.Box.Center} to {end.Box.Center}.");
                if (shortest is not { } best)
                    continue;

                found++;
                var length = 0f;
                for (var i = 1; i < result.Path.Count; i++)
                {
                    Assert.That(result.Path[i - 1].Neighbors, Does.Contain(result.Path[i]), "The path skips a tile.");
                    length += pathfinding.OctileDistance(result.Path[i - 1], result.Path[i]);
                }

                // The search weighs its estimate by a thousandth to break ties.
                Assert.That(length, Is.EqualTo(best).Within(best * 0.002f + 0.001f), $"From {start.Box.Center} to {end.Box.Center}.");
            }

            Assert.That(found, Is.GreaterThan(Searches / 2), "Too few paths to say anything.");
        });

        await pair.CleanReturnAsync();
        return;

        EntityCoordinates At(int x, int y) => new(grid, x + 0.5f, y + 0.5f);
    }

    [Test]
    public async Task SeekingPullsAsTheCosineDoes()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var interest = new float[SharedNPCSteeringSystem.InterestDirections];
            for (var degrees = 0; degrees < 360; degrees += 7)
            {
                System.Array.Clear(interest);
                var heading = Angle.FromDegrees(degrees);
                NPCSteeringSystem.ApplySeek(interest, heading.ToVec() * 3f, 0.8f);
                for (var i = 0; i < interest.Length; i++)
                {
                    var cosine = System.MathF.Cos((float) heading.Theta - i * SharedNPCSteeringSystem.InterestRadians);
                    Assert.That(interest[i], Is.EqualTo((cosine + 1f) * 0.5f * 0.8f).Within(0.0001f), $"{degrees} degrees, direction {i}.");
                }
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The length of the shortest way between two polygons, by a search with no estimate or limit. Null if there is none.</summary>
    private static float? FullSearch(PathfindingSystem pathfinding, PathPoly start, PathPoly end)
    {
        var best = new Dictionary<PathPoly, float> { [start] = 0f };
        var queue = new PriorityQueue<PathPoly, float>();
        queue.Enqueue(start, 0f);
        while (queue.TryDequeue(out var node, out var cost))
        {
            if (cost > best[node])
                continue;

            if (node == end)
                return cost;

            foreach (var next in node.Neighbors)
            {
                if ((next.Data.CollisionLayer & (int) CollisionGroup.MobMask) != 0
                    || (next.Data.CollisionMask & (int) CollisionGroup.MobLayer) != 0
                    || (next.Data.Flags & PathfindingBreadcrumbFlag.Space) != 0)
                    continue;

                var total = cost + pathfinding.OctileDistance(next, node);
                if (best.TryGetValue(next, out var known) && total >= known)
                    continue;

                best[next] = total;
                queue.Enqueue(next, total);
            }
        }

        return null;
    }
}
