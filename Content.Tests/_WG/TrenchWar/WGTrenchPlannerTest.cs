using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Content.Server._WG.TrenchWar;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.TrenchWar;

/// <summary>The trench plan: the same world from the same seed, works a man can walk, and both sides provided for.</summary>
[TestFixture]
public sealed class WGTrenchPlannerTest
{
    private const int Radius = 192;

    private static readonly int[] Seeds = { 1, 7, 42, 1916, 90210, 123456789 };

    [Test]
    public void SameSeedSamePlan()
    {
        var first = WGTrenchPlanner.Plan(1916, Radius);
        var second = WGTrenchPlanner.Plan(1916, Radius);
        Assert.That(second.Cells, Has.Count.EqualTo(first.Cells.Count));
        Assert.That(first.Cells.All(pair => second.Cells.TryGetValue(pair.Key, out var cell) && cell == pair.Value), Is.True);
        var other = WGTrenchPlanner.Plan(1917, Radius);
        Assert.That(first.Cells.All(pair => other.Cells.TryGetValue(pair.Key, out var cell) && cell == pair.Value), Is.False);
    }

    [TestCaseSource(nameof(Seeds))]
    public void WorksStayInsideTheWorld(int seed)
    {
        var plan = WGTrenchPlanner.Plan(seed, Radius);
        foreach (var cell in plan.Cells.Keys)
        {
            Assert.That(cell.X * cell.X + cell.Y * cell.Y, Is.LessThan(Radius * Radius), $"{cell} lies outside the world.");
        }
    }

    [TestCaseSource(nameof(Seeds))]
    public void EverySideHasItsWorks(int seed)
    {
        var plan = WGTrenchPlanner.Plan(seed, Radius);
        for (var side = 0; side < 2; side++)
        {
            var works = plan.Sides[side];
            Assert.Multiple(() =>
            {
                Assert.That(works.FireSteps, Has.Count.GreaterThan(60), $"Side {side} has too few fire steps.");
                Assert.That(works.Ports, Has.Count.GreaterThan(4), $"Side {side} has too few ways over the top.");
                Assert.That(works.Rear, Has.Count.GreaterThan(8), $"Side {side} has nowhere to gather.");
                Assert.That(works.Support, Has.Count.GreaterThan(8), $"Side {side} has no support line.");
                Assert.That(works.Dugouts, Has.Count.GreaterThan(4), $"Side {side} has too few dugouts.");
            });

            foreach (var post in works.FireSteps)
            {
                Assert.That(plan.Cells.GetValueOrDefault(post.Tile, WGTrenchCell.Bank), Is.EqualTo(WGTrenchCell.Floor),
                    $"The fire step at {post.Tile} is not trench floor.");
                Assert.That(plan.Cells.GetValueOrDefault(post.Tile + post.Facing, WGTrenchCell.Bank), Is.EqualTo(WGTrenchCell.Bags),
                    $"The fire step at {post.Tile} has no sandbags before it.");
                Assert.That(plan.SideOf(post.Tile), Is.EqualTo(side));
            }
        }

        Assert.That(plan.Front, Has.Count.GreaterThan(30));
    }

    /// <summary>
    /// A man on a fire step can walk along trench floor to his reserve line, and over the top through a port to the
    /// enemy's fire trench.
    /// </summary>
    [TestCaseSource(nameof(Seeds))]
    public void TrenchesJoinUp(int seed)
    {
        var plan = WGTrenchPlanner.Plan(seed, Radius);
        for (var side = 0; side < 2; side++)
        {
            var works = plan.Sides[side];
            var start = works.FireSteps[works.FireSteps.Count / 2].Tile;
            var trench = Reach(plan, start, cell => cell is WGTrenchCell.Floor or WGTrenchCell.Dugout);

            var steps = works.FireSteps.Count(post => trench.Contains(post.Tile));
            Assert.That(steps, Is.GreaterThan(works.FireSteps.Count * 0.9), $"Side {side}'s fire trench is in pieces.");
            var rear = works.Rear.Count(tile => trench.Contains(tile));
            Assert.That(rear, Is.GreaterThan(works.Rear.Count * 0.8), $"Side {side}'s reserve line can't be reached from its fire trench.");
            var dugouts = works.Dugouts.Count(tile => trench.Contains(tile));
            Assert.That(dugouts, Is.EqualTo(works.Dugouts.Count), $"A dugout of side {side} has no way in.");

            // Over the top: open mud counts as ground a man can cross, banks and bags don't.
            var open = Reach(plan, start, cell => cell is null or WGTrenchCell.Floor or WGTrenchCell.Dugout or WGTrenchCell.Gap or WGTrenchCell.Wire);
            var enemy = plan.Sides[1 - side].FireSteps;
            Assert.That(enemy.Count(post => open.Contains(post.Tile)), Is.GreaterThan(enemy.Count * 0.9),
                $"Side {side} can't get across to the enemy's fire trench.");
        }
    }

    /// <summary>Nobody sees far along a trench: no straight run of floor is longer than a bay and a bit.</summary>
    [TestCaseSource(nameof(Seeds))]
    public void NoLongStraights(int seed)
    {
        var plan = WGTrenchPlanner.Plan(seed, Radius);
        var longest = 0;
        foreach (var (cell, kind) in plan.Cells)
        {
            if (kind != WGTrenchCell.Floor)
                continue;

            foreach (var step in new[] { new Vector2i(1, 0), new Vector2i(0, 1) })
            {
                if (plan.Cells.GetValueOrDefault(cell - step, WGTrenchCell.Bank) == WGTrenchCell.Floor)
                    continue;

                var run = 1;
                while (plan.Cells.GetValueOrDefault(cell + step * run, WGTrenchCell.Bank) == WGTrenchCell.Floor)
                {
                    run++;
                }

                longest = Math.Max(longest, run);
            }
        }

        Assert.That(longest, Is.LessThanOrEqualTo(32), "A trench runs straight for too long.");
    }

    /// <summary>Writes a plan as text for the map painter: WG_TRENCH_DUMP=path, optionally WG_TRENCH_SEED.</summary>
    [Test, Explicit]
    public void Dump()
    {
        var path = Environment.GetEnvironmentVariable("WG_TRENCH_DUMP");
        if (string.IsNullOrEmpty(path))
            Assert.Ignore("Set WG_TRENCH_DUMP to a file path.");

        var seed = int.TryParse(Environment.GetEnvironmentVariable("WG_TRENCH_SEED"), out var given) ? given : 1916;
        var plan = WGTrenchPlanner.Plan(seed, Radius);
        var text = new StringBuilder();
        text.AppendLine($"radius {Radius} seed {seed} horizontal {plan.Horizontal}");
        foreach (var (cell, kind) in plan.Cells)
        {
            text.AppendLine($"c {cell.X} {cell.Y} {(int) kind}");
        }

        for (var side = 0; side < 2; side++)
        {
            foreach (var post in plan.Sides[side].FireSteps) text.AppendLine($"f {side} {post.Tile.X} {post.Tile.Y}");
            foreach (var post in plan.Sides[side].Ports) text.AppendLine($"p {side} {post.Tile.X} {post.Tile.Y}");
            foreach (var tile in plan.Sides[side].Rear) text.AppendLine($"r {side} {tile.X} {tile.Y}");
            foreach (var tile in plan.Sides[side].Dugouts) text.AppendLine($"d {side} {tile.X} {tile.Y}");
        }

        foreach (var tile in plan.Front) text.AppendLine($"n {tile.X} {tile.Y}");
        File.WriteAllText(path!, text.ToString());
    }

    /// <summary>Every tile that can be walked to from a start, four ways, over cells the test allows; null is open mud.</summary>
    private static HashSet<Vector2i> Reach(WGTrenchPlan plan, Vector2i start, Func<WGTrenchCell?, bool> passable)
    {
        var seen = new HashSet<Vector2i> { start };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var step in new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) })
            {
                var next = at + step;
                if (next.X * next.X + next.Y * next.Y >= Radius * Radius || seen.Contains(next))
                    continue;

                WGTrenchCell? cell = plan.Cells.TryGetValue(next, out var kind) ? kind : null;
                if (!passable(cell))
                    continue;

                seen.Add(next);
                queue.Enqueue(next);
            }
        }

        return seen;
    }
}
