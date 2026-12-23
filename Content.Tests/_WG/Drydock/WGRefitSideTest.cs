using System.Numerics;
using Content.Shared._WG.Drydock;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Drydock;

/// <summary>Each wall falls on one side of the ship, named from the helm, and a side order survives its trip as a refit id.</summary>
[TestFixture]
[TestOf(typeof(WGRefitSideOrder))]
public sealed class WGRefitSideTest
{
    private static readonly Box2 Hull = new(0, 0, 10, 40);

    [TestCase(5f, 39f, WGRefitSide.Front)]
    [TestCase(5f, 1f, WGRefitSide.Back)]
    [TestCase(0.5f, 20f, WGRefitSide.Left)]
    [TestCase(9.5f, 20f, WGRefitSide.Right)]
    public void SidesFollowTheHull(float x, float y, WGRefitSide side)
    {
        Assert.That(WGRefitSideOrder.SideOf(new Vector2(x, y), Hull, Angle.Zero), Is.EqualTo(side));
    }

    /// <summary>A helm turned a quarter left has the hull's left as its front.</summary>
    [Test]
    public void FrontIsTheHelms()
    {
        Assert.That(WGRefitSideOrder.SideOf(new Vector2(0.5f, 20f), Hull, Angle.FromDegrees(90)), Is.EqualTo(WGRefitSide.Front));
        Assert.That(WGRefitSideOrder.SideOf(new Vector2(5f, 39f), Hull, Angle.FromDegrees(90)), Is.EqualTo(WGRefitSide.Right));
    }

    [Test]
    public void OrdersRoundTrip()
    {
        var key = WGRefitSideOrder.Key("WGRefitDurasteel", WGRefitSide.Left);
        Assert.That(WGRefitSideOrder.TryParse(key, out var refit, out var side), Is.True);
        Assert.That(refit, Is.EqualTo("WGRefitDurasteel"));
        Assert.That(side, Is.EqualTo(WGRefitSide.Left));
        Assert.That(WGRefitSideOrder.TryParse("WGRefitDurasteel", out _, out _), Is.False);
        Assert.That(WGRefitSideOrder.TryParse("WGRefitDurasteel@Up", out _, out _), Is.False);
        Assert.That(WGRefitSideOrder.TryParse(null, out _, out _), Is.False);
    }
}
