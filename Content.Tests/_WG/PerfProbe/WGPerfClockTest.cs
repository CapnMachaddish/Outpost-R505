using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.EntityCensus;
using Content.Server._WG.PerfProbe;
using NUnit.Framework;

namespace Content.Tests._WG.PerfProbe;

/// <summary>Checks the probe's sums: tick spreads and bins, the cursor, and counts kept minute by minute.</summary>
[TestFixture]
[TestOf(typeof(WGPerfClock))]
public sealed class WGPerfClockTest
{
    private const double Budget = 1000.0 / 30;

    [Test]
    public void SumsUpTicks()
    {
        var clock = new WGPerfClock();
        for (var i = 1; i <= 20; i++)
        {
            clock.Tick(i, Budget);
        }

        clock.Tick(50, Budget);
        var ticks = clock.Close();
        Assert.That(ticks, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(ticks.Measured, Is.EqualTo(21));
            Assert.That(ticks.Min, Is.EqualTo(1));
            Assert.That(ticks.Max, Is.EqualTo(50));
            Assert.That(ticks.P95, Is.EqualTo(20));
            Assert.That(ticks.Avg, Is.EqualTo(260.0 / 21).Within(0.001));
            Assert.That(ticks.Over, Is.EqualTo(1));
            Assert.That(ticks.Bins.Sum(b => b[1]), Is.EqualTo(21));
        });

        Assert.That(clock.Close(), Is.Null, "Closing starts over.");
    }

    [Test]
    public void ALongStallIsNotLost()
    {
        var clock = new WGPerfClock();
        clock.Tick(7400, Budget);
        var ticks = clock.Close();
        Assert.That(ticks, Is.Not.Null);
        Assert.That(ticks.Max, Is.EqualTo(7400));
        Assert.That(ticks.Bins, Has.Length.EqualTo(1));
        Assert.That(ticks.Bins[0], Is.EqualTo(new[] { WGPerfClock.EdgesMs.Length, 1 }));
    }

    [TestCase(0.2, 0)]
    [TestCase(1.0, 0)]
    [TestCase(1.01, 1)]
    [TestCase(40.0, 39)]
    [TestCase(41.0, 40)]
    public void BinsHoldUpToTheirEdge(double ms, int bin)
    {
        Assert.That(WGPerfClock.BinOf(ms), Is.EqualTo(bin));
    }

    [Test]
    public void AnswersWhatCameAfter()
    {
        var fast = new WGPerfFast(Enumerable.Range(5, 4).Select(i => new WGPerfSecond { Seq = i }).ToArray(), 30, Budget, true);
        Assert.Multiple(() =>
        {
            Assert.That(fast.Oldest, Is.EqualTo(5));
            Assert.That(fast.Latest, Is.EqualTo(8));
            Assert.That(fast.Since(6, 100).Select(s => s.Seq), Is.EqualTo(new[] { 7L, 8L }));
            Assert.That(fast.Since(0, 2).Select(s => s.Seq), Is.EqualTo(new[] { 7L, 8L }));
            Assert.That(fast.Since(8, 100), Is.Empty);
        });
    }

    [Test]
    public void CountsChangeByTheMinute()
    {
        var history = new WGCountHistory();
        Assert.That(history.LastMinute("a"), Is.Zero);
        for (var minute = 0; minute <= 14; minute++)
        {
            history.Mark(new Dictionary<string, int> { ["a"] = minute * 10 });
        }

        Assert.Multiple(() =>
        {
            Assert.That(history.LastMinute("a"), Is.EqualTo(10));
            Assert.That(history.SinceOldest("a", 145), Is.EqualTo(105), "Ten minutes back, not to the start.");
            Assert.That(history.SinceOldest("new", 3), Is.EqualTo(3));
        });
    }

    [Test]
    public void FlowKeepsWhatIsAlive()
    {
        var flow = new WGPrototypeFlow();
        flow.Made("a");
        flow.Made("a");
        flow.Made("b");
        flow.Gone("b");
        flow.Mark();
        flow.Gone("a");

        Assert.Multiple(() =>
        {
            Assert.That(flow.Counts, Is.EqualTo(new Dictionary<string, int> { ["a"] = 1 }));
            Assert.That(flow.MinuteSpawned, Is.EqualTo(new Dictionary<string, int> { ["a"] = 2, ["b"] = 1 }));
            Assert.That(flow.MinuteDeleted, Is.EqualTo(new Dictionary<string, int> { ["b"] = 1 }));
            Assert.That(flow.Spawned, Is.EqualTo(3));
            Assert.That(flow.Deleted, Is.EqualTo(2));
        });

        flow.Mark();
        Assert.That(flow.MinuteSpawned, Is.Empty);
        Assert.That(flow.MinuteDeleted, Is.EqualTo(new Dictionary<string, int> { ["a"] = 1 }));
    }
}
