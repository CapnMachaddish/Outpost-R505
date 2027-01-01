using System.Linq;
using System.Numerics;
using Content.Server._WG.SafeZones;
using NUnit.Framework;

namespace Content.Tests._WG.SafeZones;

[TestFixture]
[TestOf(typeof(WGSafeZoneMath))]
public sealed class WGSafeZoneMathTest
{
    [Test]
    public void AShipIsLetGoWithItsWholeHullOutside()
    {
        Assert.That(WGSafeZoneMath.ReleaseDistance(100f, 20f, 256f, 8f, 100f), Is.EqualTo(284f));
        Assert.That(WGSafeZoneMath.ReleaseDistance(280f, 20f, 256f, 8f, 100f), Is.EqualTo(284f), "Its hull still reaches in.");
        Assert.That(WGSafeZoneMath.ReleaseDistance(400f, 20f, 256f, 8f, 100f), Is.EqualTo(500f), "One already out goes further off.");
    }

    [Test]
    public void SpeedChangesByNoMoreThanAStep()
    {
        var slowed = WGSafeZoneMath.Approach(new Vector2(30f, 0f), Vector2.Zero, 2f);
        Assert.That(slowed, Is.EqualTo(new Vector2(28f, 0f)));
        Assert.That(WGSafeZoneMath.Approach(new Vector2(1f, 0f), new Vector2(0f, 1f), 5f), Is.EqualTo(new Vector2(0f, 1f)));
        Assert.That(WGSafeZoneMath.Slow(-0.5f, 0.2f), Is.EqualTo(-0.3f).Within(0.0001f));
        Assert.That(WGSafeZoneMath.Slow(0.1f, 0.2f), Is.Zero);
    }

    [Test]
    public void NoHeadingLeadsBackIn()
    {
        Assert.That(WGSafeZoneMath.Turns, Has.Length.GreaterThan(1));
        Assert.That(WGSafeZoneMath.Turns[0], Is.Zero, "Straight out is tried first.");
        Assert.That(WGSafeZoneMath.Turns.All(turn => turn is >= -135f and <= 135f));
        Assert.That(WGSafeZoneMath.Turns.Distinct().Count(), Is.EqualTo(WGSafeZoneMath.Turns.Length));
    }
}
