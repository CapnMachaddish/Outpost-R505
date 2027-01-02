using Content.Server._WG.PerfProbe;
using NUnit.Framework;

namespace Content.Tests._WG.PerfProbe;

/// <summary>Checks that a comparison sets neighbouring windows against each other, and only those with about the same load.</summary>
[TestFixture]
[TestOf(typeof(WGPerfCompareSystem))]
public sealed class WGPerfCompareJudgeTest
{
    [Test]
    public void AWorldThatGrowsDoesNotCount()
    {
        // Each window is a millisecond dearer than the one before, and the setting saves two.
        var verdict = WGPerfCompareSystem.Judge(
        [
            Window(on: false, avg: 20, p95: 30),
            Window(on: true, avg: 19, p95: 28),
            Window(on: false, avg: 22, p95: 32),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(verdict.Pairs, Is.EqualTo(new[] { -1.0, -3.0 }), "On is set against off, whichever came first.");
            Assert.That(verdict.Avg, Is.EqualTo(-2));
            Assert.That(verdict.P95, Is.EqualTo(-3));
            Assert.That(verdict.LeftOut, Is.Zero);
            Assert.That(verdict.OneWay, Is.False);
        });
    }

    [Test]
    public void NorDoesItWithMorePairsOfOneKind()
    {
        // Each window is a millisecond dearer than the one before, and the setting does nothing. It is turned on twice
        // and off once.
        var verdict = WGPerfCompareSystem.Judge(
        [
            Window(on: false, avg: 20, p95: 30),
            Window(on: true, avg: 21, p95: 31),
            Window(on: false, avg: 22, p95: 32),
            Window(on: true, avg: 23, p95: 33),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(verdict.Pairs, Is.EqualTo(new[] { 1.0, -1.0, 1.0 }));
            Assert.That(verdict.Avg, Is.Zero);
            Assert.That(verdict.P95, Is.Zero);
            Assert.That(verdict.OneWay, Is.False);
        });
    }

    [Test]
    public void OnePairLeavesGrowthIn()
    {
        var verdict = WGPerfCompareSystem.Judge([Window(on: false, avg: 20, p95: 30), Window(on: true, avg: 21, p95: 32)]);

        Assert.Multiple(() =>
        {
            Assert.That(verdict.Avg, Is.EqualTo(1));
            Assert.That(verdict.P95, Is.EqualTo(2));
            Assert.That(verdict.OneWay, "Nothing says how much of it is growth.");
        });
    }

    [Test]
    public void UnequalLoadIsLeftOut()
    {
        var verdict = WGPerfCompareSystem.Judge(
        [
            Window(on: false, avg: 20, p95: 30),
            Window(on: true, avg: 25, p95: 35, alive: 156),
            Window(on: false, avg: 21, p95: 31, alive: 152),
            Window(on: true, avg: 30, p95: 40, alive: 152, entities: 520_000),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(verdict.Pairs, Is.EqualTo(new[] { 4.0 }), "Six people more, and 4% more entities, are too many.");
            Assert.That(verdict.LeftOut, Is.EqualTo(2));
        });
    }

    [Test]
    public void OneWindowSaysNothing()
    {
        Assert.That(WGPerfCompareSystem.Judge([Window(on: true, avg: 20, p95: 30)]).Pairs, Is.Empty);
    }

    private static WGPerfWindow Window(bool on, double avg, double p95, double alive = 150, double entities = 500_000)
    {
        return new WGPerfWindow(on, new WGPerfTicks(18_000, 10, avg, p95, 100, 0, []), alive, entities, 400);
    }
}
