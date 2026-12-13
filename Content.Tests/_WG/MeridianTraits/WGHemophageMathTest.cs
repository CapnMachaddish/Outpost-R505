using Content.Shared._WG.MeridianTraits.Hemophage;
using NUnit.Framework;

namespace Content.Tests._WG.MeridianTraits;

/// <summary>Checks the hemophage's interpolation, hunger stages, blood gauge and default drain curve.</summary>
[TestFixture]
[TestOf(typeof(WGHemophageMath))]
public sealed class WGHemophageMathTest
{
    /// <summary>A normal bloodstream in units, for turning the component's ratios into the numbers players see.</summary>
    private const float Normal = 300f;

    private static readonly float[] Xs = { 0f, 0.1f, 0.4f, 1f };
    private static readonly float[] Ys = { 0.4f, 0.8f, 1.5f, 4f };

    [Test]
    public void InterpolateHitsEachPoint()
    {
        for (var i = 0; i < Xs.Length; i++)
        {
            Assert.That(WGHemophageMath.Interpolate(Xs[i], Xs, Ys), Is.EqualTo(Ys[i]).Within(1e-5));
        }
    }

    [Test]
    public void InterpolateIsLinearBetweenPoints()
    {
        // Halfway from standing (0.1) to walking (0.4): halfway from 0.8 to 1.5.
        Assert.That(WGHemophageMath.Interpolate(0.25f, Xs, Ys), Is.EqualTo(1.15f).Within(1e-5));
        Assert.That(WGHemophageMath.Interpolate(0.7f, Xs, Ys), Is.EqualTo(2.75f).Within(1e-5));
    }

    [TestCase(-1f, 0.4f)]
    [TestCase(2f, 4f)]
    [TestCase(float.NegativeInfinity, 0.4f)]
    [TestCase(float.PositiveInfinity, 4f)]
    public void InterpolateHoldsFlatPastTheEnds(float x, float expected)
    {
        Assert.That(WGHemophageMath.Interpolate(x, Xs, Ys), Is.EqualTo(expected).Within(1e-5));
    }

    [Test]
    public void InterpolateOfNoPointsIsZero()
    {
        Assert.That(WGHemophageMath.Interpolate(0.5f, new float[0], new float[0]), Is.Zero);
    }

    [Test]
    public void InterpolateUsesOnlyPairedPoints()
    {
        // The extra x has no y, so the curve ends at the last pair.
        Assert.That(WGHemophageMath.Interpolate(5f, new[] { 0f, 1f, 2f }, new[] { 10f, 20f }), Is.EqualTo(20f).Within(1e-5));
    }

    [Test]
    public void StagesFollowTheDefaultThresholds()
    {
        var comp = new WGHemophageComponent();
        WGHemophageHunger StageAt(float units) =>
            WGHemophageMath.Stage(units / Normal, comp.SatedRatio, comp.FedRatio, comp.HungryRatio);

        Assert.Multiple(() =>
        {
            Assert.That(StageAt(535f), Is.EqualTo(WGHemophageHunger.Sated));
            Assert.That(StageAt(450f), Is.EqualTo(WGHemophageHunger.Sated));
            Assert.That(StageAt(449f), Is.EqualTo(WGHemophageHunger.Fed));
            Assert.That(StageAt(430f), Is.EqualTo(WGHemophageHunger.Fed), "A hemophage starts fed.");
            Assert.That(StageAt(360f), Is.EqualTo(WGHemophageHunger.Fed));
            Assert.That(StageAt(359f), Is.EqualTo(WGHemophageHunger.Hungry));
            Assert.That(StageAt(300f), Is.EqualTo(WGHemophageHunger.Hungry));
            Assert.That(StageAt(299f), Is.EqualTo(WGHemophageHunger.Starving));
            Assert.That(StageAt(0f), Is.EqualTo(WGHemophageHunger.Starving));
        });
    }

    [Test]
    public void StartingPoolIsFed()
    {
        var comp = new WGHemophageComponent();
        Assert.That(WGHemophageMath.Stage(comp.StartRatio, comp.SatedRatio, comp.FedRatio, comp.HungryRatio),
            Is.EqualTo(WGHemophageHunger.Fed));
    }

    [Test]
    public void GaugeMarksEachStageBoundary()
    {
        var comp = new WGHemophageComponent();
        short Gauge(float ratio) => WGHemophageMath.GaugeSeverity(ratio, comp.DeathRatio, comp.HungryRatio, comp.FedRatio,
            comp.SatedRatio, comp.MaxRatio);

        Assert.Multiple(() =>
        {
            Assert.That(Gauge(comp.DeathRatio), Is.EqualTo(0));
            Assert.That(Gauge(comp.HungryRatio), Is.EqualTo(4));
            Assert.That(Gauge(comp.FedRatio), Is.EqualTo(6));
            Assert.That(Gauge(comp.SatedRatio), Is.EqualTo(9));
            Assert.That(Gauge(comp.MaxRatio), Is.EqualTo(10));
            Assert.That(Gauge(0f), Is.EqualTo(0), "Below the death line the gauge stays empty.");
            Assert.That(Gauge(comp.MaxRatio * 2f), Is.EqualTo(10), "Past a full pool the gauge stays full.");
        });
    }

    [Test]
    public void GaugeNeverFallsAsBloodRises()
    {
        var comp = new WGHemophageComponent();
        short last = 0;
        for (var units = 0f; units <= 600f; units += 1f)
        {
            var gauge = WGHemophageMath.GaugeSeverity(units / Normal, comp.DeathRatio, comp.HungryRatio, comp.FedRatio,
                comp.SatedRatio, comp.MaxRatio);
            Assert.That(gauge, Is.InRange(0, 10));
            Assert.That(gauge, Is.GreaterThanOrEqualTo(last), $"The gauge fell at {units}u.");
            last = gauge;
        }
    }

    [Test]
    public void DefaultDrainMatchesTheActivityTable()
    {
        var comp = new WGHemophageComponent();
        float UnitsPerMinute(float level) =>
            WGHemophageMath.Interpolate(level, comp.DrainLevels, comp.DrainPerMinute) * Normal;

        Assert.Multiple(() =>
        {
            Assert.That(UnitsPerMinute(0f), Is.EqualTo(0.4f).Within(1e-4), "At rest.");
            Assert.That(UnitsPerMinute(0.1f), Is.EqualTo(0.8f).Within(1e-4), "Standing.");
            Assert.That(UnitsPerMinute(0.4f), Is.EqualTo(1.5f).Within(1e-4), "Walking.");
            Assert.That(UnitsPerMinute(1f), Is.EqualTo(4f).Within(1e-4), "Sprinting or fighting.");
            Assert.That(comp.DrainCeilingPerMinute * Normal, Is.EqualTo(3.96f).Within(0.01f), "The old flat drain caps it.");
        });
    }

    [Test]
    public void MasterOfTheHouseOutpacesTheHardestDrain()
    {
        var comp = new WGHemophageComponent();
        Assert.That(comp.MasterRegenPerSecond * 60f, Is.GreaterThan(comp.DrainCeilingPerMinute),
            "Master of the House must refill a starving pool faster than the tumor can use it.");
    }
}
