using Content.Shared._WG.TitleScreen;
using NUnit.Framework;

namespace Content.Tests._WG.TitleScreen;

/// <summary>The neon rule's effect names, waits and shapes.</summary>
[TestFixture]
[TestOf(typeof(WGNeonTimings))]
public sealed class WGNeonTimingsTest
{
    /// <summary>Each effect's panel name reads back as that effect, and an unknown name is refused.</summary>
    [Test]
    public void IdsRoundTrip()
    {
        foreach (var effect in WGNeonTimings.All)
        {
            Assert.That(WGNeonTimings.TryParse(WGNeonTimings.Id(effect), out var parsed), Is.True);
            Assert.That(parsed, Is.EqualTo(effect));
        }

        Assert.That(WGNeonTimings.TryParse("confetti", out _), Is.False);
    }

    /// <summary>Only the random effects get waits, scaled by the rate, and a rate of zero stops them.</summary>
    [Test]
    public void OnlyRandomEffectsWait()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Pulse, 1f, 0.5f), Is.Null);
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Charge, 1f, 0.5f), Is.Null);
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Sweep, 0f, 0.5f), Is.Null, "a rate of zero turns random effects off");
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Sweep, 1f, 0f), Is.EqualTo(45f));
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Sweep, 1f, 1f), Is.EqualTo(90f));
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Sweep, 2f, 0f), Is.EqualTo(22.5f), "twice the rate, half the wait");
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Sweep, 100f, 0f), Is.EqualTo(45f / WGNeonTimings.MaxRandomRate));
        });
    }

    /// <summary>A wait kept at rate 1 and run down at the rate's scale lasts as long as one rolled at that rate.</summary>
    [Test]
    public void WaitsFollowTheRate()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGNeonTimings.RateScale(0f), Is.Zero);
            Assert.That(WGNeonTimings.RateScale(-1f), Is.Zero);
            Assert.That(WGNeonTimings.RateScale(2f), Is.EqualTo(2f));
            Assert.That(WGNeonTimings.RateScale(100f), Is.EqualTo(WGNeonTimings.MaxRandomRate));
            var atOne = WGNeonTimings.NextWait(WGNeonEffect.Sweep, 1f, 0.3f)!.Value;
            foreach (var rate in new[] { 0.5f, 1f, 3f, 10f })
            {
                Assert.That(atOne / WGNeonTimings.RateScale(rate),
                    Is.EqualTo(WGNeonTimings.NextWait(WGNeonEffect.Sweep, rate, 0.3f)!.Value).Within(1e-3f));
            }
        });
    }
    /// <summary>The stutter settles, the ticks fade in and out, the sweep crosses the whole rule and a charge fades.</summary>
    [Test]
    public void Shapes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGNeonTimings.StutterBrightness(0.05f), Is.LessThan(1f));
            Assert.That(WGNeonTimings.StutterBrightness(0.9f), Is.EqualTo(1f), "a stutter settles");
            Assert.That(WGNeonTimings.TicksStrength(0f), Is.Zero);
            Assert.That(WGNeonTimings.TicksStrength(0.5f), Is.EqualTo(1f));
            Assert.That(WGNeonTimings.TicksStrength(1f), Is.Zero);
            Assert.That(WGNeonTimings.SweepCentre(0f), Is.LessThan(0f), "the sweep starts off the rule");
            Assert.That(WGNeonTimings.SweepCentre(1f), Is.GreaterThan(1f), "and ends off it");
            Assert.That(WGNeonTimings.ChargeStrength(0.01f), Is.GreaterThan(WGNeonTimings.ChargeStrength(0.5f)));
            Assert.That(WGNeonTimings.ChargeStrength(-1f), Is.Zero, "nothing when no charge is playing");
        });
    }

    /// <summary>A charge carries the colours a whole spectrum, quickest at the press, whatever the frame sizes.</summary>
    [Test]
    public void ChargeRacesTheColours()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGNeonTimings.ChargeStrength(0f), Is.EqualTo(1f), "full strength at the press");
            Assert.That(WGNeonTimings.ChargeTravel(0f, 1f), Is.EqualTo(WGNeonTimings.ChargeDistance).Within(1e-5f),
                "a whole charge carries the colours its full distance");
            Assert.That(WGNeonTimings.ChargeDistance, Is.GreaterThanOrEqualTo(1f),
                "far enough to run through the whole spectrum");
            Assert.That(WGNeonTimings.ChargeTravel(0f, 0.5f), Is.GreaterThan(WGNeonTimings.ChargeTravel(0.5f, 1f)),
                "quickest at the press");
            Assert.That(WGNeonTimings.ChargeTravel(0f, 0.25f) + WGNeonTimings.ChargeTravel(0.25f, 1f),
                Is.EqualTo(WGNeonTimings.ChargeDistance).Within(1e-5f), "frames add up whatever their size");
            Assert.That(WGNeonTimings.ChargeTravel(1f, 1.5f), Is.Zero, "nothing past the end");
        });
    }

    /// <summary>A copy of the settings can change without touching the original.</summary>
    [Test]
    public void SettingsCloneIsIndependent()
    {
        var settings = new WGNeonSettings();
        var copy = settings.Clone();
        copy.Enabled.Remove(WGNeonEffect.Sweep);
        copy.RandomRate = 3f;
        Assert.That(settings.Enabled, Does.Contain(WGNeonEffect.Sweep));
        Assert.That(settings.RandomRate, Is.EqualTo(1f));
        Assert.That(settings.Enabled, Has.Count.EqualTo(WGNeonTimings.All.Length), "every effect starts enabled");
    }
}
