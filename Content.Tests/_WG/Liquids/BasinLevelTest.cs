using Content.Shared._WG.Liquids;
using Content.Shared.FixedPoint;
using NUnit.Framework;

namespace Content.Tests._WG.Liquids;

/// <summary>Checks waterline height on flat and stepped beds, including a fractional last unit.</summary>
[TestFixture]
public sealed class BasinLevelTest
{
    [TestCase(0, -1f)]
    [TestCase(250, -0.75f)]
    [TestCase(500, -0.5f)]
    [TestCase(1000, -0.25f)]
    [TestCase(1500, 0f)]
    [TestCase(2000, 0f)]
    public void Stepped(int volume, float expected)
    {
        var bed = new WGBasinLevel();
        bed.Add(500);
        bed.Add(1000);
        Assert.That(bed.Surface(FixedPoint2.New(volume)),
            Is.EqualTo(expected).Within(0.000001));
    }

    [Test]
    public void SplitAcrossRepeatedShelves()
    {
        var bed = new WGBasinLevel();
        foreach (var depth in new[] { 250, 1000, 500, 1000, 500 })
            bed.Add(depth);
        Assert.That(bed.Surface(2000), Is.EqualTo(-0.25d));
        bed.Remove(1000);
        Assert.That(bed.Surface(1250), Is.EqualTo(-0.25d));
        bed.Remove(1000);
        bed.Remove(250);
        Assert.That(bed.Uniform);
        Assert.That(bed.Surface(500), Is.EqualTo(-0.25d));
    }

    [Test]
    public void IntakeStopsAtItsShelf()
    {
        var bed = new WGBasinLevel();
        foreach (var depth in new[] { 1500, 1000, 500, 1500 })
            bed.Add(depth);
        var volume = FixedPoint2.FromCents(250001);
        Assert.That(bed.AvailableAbove(500, volume), Is.EqualTo(FixedPoint2.FromCents(1)));
        Assert.That(bed.AvailableAbove(500, 2499), Is.EqualTo(FixedPoint2.Zero));
        Assert.That(bed.AvailableAbove(1000, volume), Is.EqualTo(FixedPoint2.FromCents(150001)));
        Assert.That(bed.AvailableAbove(1500, volume), Is.EqualTo(volume));
    }

    [Test]
    public void Flat()
    {
        var bed = new WGBasinLevel();
        for (var i = 0; i < 3; i++)
            bed.Add(1000);
        Assert.That(bed.Surface(FixedPoint2.FromCents(1)),
            Is.EqualTo(-0.999996667f).Within(0.0000001));
    }
}
