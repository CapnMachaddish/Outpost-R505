#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Shapes;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shapes;

/// <summary>Every shape of land keeps its promises for every number: a core, gates in reach, and enough land.</summary>
[TestFixture]
public sealed class LandPlannerTest
{
    private const int Half = 72;
    private const int Core = 18;
    private const int Numbers = 150;

    [Test]
    public async Task EveryShapeKeepsItsPromises()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        List<WGLandShapePrototype> shapes = new();
        await server.WaitAssertion(() =>
        {
            shapes = server.ProtoMan.EnumeratePrototypes<WGLandShapePrototype>().ToList();
            Assert.That(shapes, Is.Not.Empty);
            foreach (var shape in shapes)
            {
                Assert.That(server.ResolveDependency<ILocalizationManager>().HasString(shape.Name), $"{shape.ID} has no name.");
            }
        });
        await pair.CleanReturnAsync();

        var faults = new List<string>();
        Parallel.ForEach(shapes.SelectMany(shape => Enumerable.Range(1, Numbers).Select(seed => (shape, seed))),
            new ParallelOptions { MaxDegreeOfParallelism = 4 }, run =>
            {
                if (Fault(run.shape.Land, run.shape.Outside != WGLandOutside.Wood, run.seed, Gates(run.seed)) is not { } fault)
                    return;

                lock (faults)
                {
                    faults.Add($"{run.shape.ID} {run.seed}: {fault}");
                }
            });
        Assert.That(faults, Is.Empty);
    }

    /// <summary>A shape that has hardly any land of its own grows until it has enough, whatever number it gets.</summary>
    [Test]
    public void AShapeWithTooLittleLandGrows()
    {
        var shapes = new List<WGLandRule[]>
        {
            new WGLandRule[] { new WGLandPatches { More = -1 } },
            new WGLandRule[] { new WGLandPatches { Broad = 0, Fine = 0, More = -1000 } },
            new WGLandRule[] { new WGLandRing(), new WGLandPatches { More = -3 } },
        };
        Assert.Multiple(() =>
        {
            for (var i = 0; i < shapes.Count; i++)
            for (var seed = 1; seed <= 20; seed++)
            {
                Assert.That(Fault(shapes[i], true, seed, new List<Vector2i>()), Is.Null, $"Shape {i}, number {seed}, no gates");
                Assert.That(Fault(shapes[i], true, seed, Gates(seed)), Is.Null, $"Shape {i}, number {seed}");
            }
        });
    }

    [Test]
    public void TheSameNumberGivesTheSameLand()
    {
        var rules = new List<WGLandRule> { new WGLandRing(), new WGLandPatches { Broad = 1, More = 0.5f } };
        var gates = Gates(3);
        var first = WGLandPlanner.Plan(rules, true, 3, Half, Core, gates);
        var again = WGLandPlanner.Plan(rules, true, 3, Half, Core, gates);
        var other = WGLandPlanner.Plan(rules, true, 4, Half, Core, gates);
        Assert.Multiple(() =>
        {
            Assert.That(Tiles(again), Is.EqualTo(Tiles(first)));
            Assert.That(Tiles(other), Is.Not.EqualTo(Tiles(first)));
        });
    }

    private static string? Fault(IReadOnlyList<WGLandRule> rules, bool shore, int seed, List<Vector2i> gates)
    {
        var plan = WGLandPlanner.Plan(rules, shore, seed, Half, Core, gates);
        for (var x = -Core; x < Core; x++)
        for (var y = -Core; y < Core; y++)
        {
            if (plan[x, y] != WGLandTile.Core)
                return "the core isn't land";
        }

        if (plan.Share < WGLandPlanner.LeastLand)
            return $"only {plan.Share:P0} is land";

        var reached = new HashSet<Vector2i> { Vector2i.Zero };
        var open = new Stack<Vector2i>();
        open.Push(Vector2i.Zero);
        while (open.TryPop(out var tile))
        {
            foreach (var step in new Vector2i[] { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) })
            {
                var next = tile + step;
                if (plan.Contains(next.X, next.Y) && plan[next.X, next.Y] != WGLandTile.Outside && reached.Add(next))
                    open.Push(next);
            }
        }

        return gates.All(reached.Contains) ? null : "a gate is out of reach";
    }

    /// <summary>Five gates, at least one on each edge.</summary>
    private static List<Vector2i> Gates(int seed)
    {
        var random = new Random(seed);
        return Enumerable.Range(0, 5).Select(i =>
        {
            var along = random.Next(-Half + 10, Half - 10);
            return (i % 4) switch
            {
                0 => new Vector2i(along, Half - 1),
                1 => new Vector2i(Half - 1, along),
                2 => new Vector2i(along, -Half),
                _ => new Vector2i(-Half, along),
            };
        }).ToList();
    }

    private static List<WGLandTile> Tiles(WGLandPlan plan)
    {
        var tiles = new List<WGLandTile>();
        for (var y = -Half; y < Half; y++)
        for (var x = -Half; x < Half; x++)
        {
            tiles.Add(plan[x, y]);
        }

        return tiles;
    }
}
