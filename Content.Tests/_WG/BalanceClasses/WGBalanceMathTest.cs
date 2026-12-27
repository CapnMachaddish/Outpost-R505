using System.Collections.Generic;
using Content.Shared._WG.BalanceClasses;
using NUnit.Framework;
using Robust.Shared.Prototypes;

namespace Content.Tests._WG.BalanceClasses;

[TestFixture]
[TestOf(typeof(WGBalanceMath))]
public sealed class WGBalanceMathTest
{
    private static WGBalanceGroupPrototype Group()
    {
#pragma warning disable RA0039 // A group of the test's own, not one from the files.
        return new WGBalanceGroupPrototype
#pragma warning restore RA0039
        {
            Situations = new() { ["Near"] = 4f, ["Far"] = 10f, ["Wall"] = 100f },
            Floor = 0.5f,
            Bands = new List<float> { 1f, 2f, 4f, 8f },
        };
    }

    [Test]
    public void StrengthIsTheMeanOfTheTwoBest()
    {
        var seconds = new Dictionary<ProtoId<WGBalanceSituationPrototype>, float> { ["Near"] = 4f, ["Far"] = 5f, ["Wall"] = 1000f };
        var (strength, best) = WGBalanceMath.Strength(Group(), seconds);
        Assert.That(strength, Is.EqualTo(1.5f).Within(0.001f));
        Assert.That(best, Is.EqualTo((ProtoId<WGBalanceSituationPrototype>) "Far"));
    }

    [TestCase(0.4f, null, 0)]
    [TestCase(0.5f, null, 1)]
    [TestCase(1.05f, null, 2)]
    [TestCase(1.05f, 1, 1)] // 5% past the edge: stays
    [TestCase(1.15f, 1, 2)]
    [TestCase(0.95f, 2, 2)]
    [TestCase(0.85f, 2, 1)]
    [TestCase(0.48f, 1, 1)]
    [TestCase(0.4f, 1, 0)]
    [TestCase(9f, 2, 5)]
    [TestCase(100f, null, 5)]
    public void AnItemKeepsItsClassUntilWellPastTheEdge(float strength, int? previous, int expected)
    {
        Assert.That(WGBalanceMath.Class(Group(), strength, previous), Is.EqualTo(expected));
    }

    [Test]
    public void LabelsMoveAnItemHalfAClassAtMost()
    {
        var group = Group();
        // Each class is twice the one before, so half a class is the root of two.
        Assert.That(WGBalanceMath.Adjust(group, 1f, 5f), Is.EqualTo(1.414f).Within(0.001f));
        Assert.That(WGBalanceMath.Adjust(group, 1f, -5f), Is.EqualTo(0.707f).Within(0.001f));
        Assert.That(WGBalanceMath.Adjust(group, 1f, 0f), Is.EqualTo(1f));
    }

    [Test]
    public void KnockoutsCountOnlyIfTheGroupSaysSo()
    {
        var group = Group();
        var any = new Dictionary<ProtoId<WGBalanceSituationPrototype>, float> { ["Near"] = 1f, ["Far"] = 10f };
        var injury = new Dictionary<ProtoId<WGBalanceSituationPrototype>, float> { ["Near"] = 8f };
        Assert.That(WGBalanceMath.Stuns(group, any, injury), Is.True);
        Assert.That(WGBalanceMath.Counted(group, any, injury)["Near"], Is.EqualTo(1f));
        group.KnockoutsCount = false;
        Assert.That(WGBalanceMath.Counted(group, any, injury)["Near"], Is.EqualTo(8f));
        Assert.That(WGBalanceMath.Counted(group, any, injury)["Far"], Is.EqualTo(10f));
        Assert.That(WGBalanceMath.Stuns(group, any, new Dictionary<ProtoId<WGBalanceSituationPrototype>, float>()), Is.False);
    }

    [Test]
    public void OutclassedMeansSlowerEverywhere()
    {
        var slow = new Dictionary<ProtoId<WGBalanceSituationPrototype>, float> { ["Near"] = 5f, ["Far"] = 9f, ["Wall"] = 200f };
        var fast = new Dictionary<ProtoId<WGBalanceSituationPrototype>, float> { ["Near"] = 4f, ["Far"] = 8f, ["Wall"] = 100f };
        Assert.That(WGBalanceMath.Outclassed(Group(), slow, fast), Is.True);
        Assert.That(WGBalanceMath.Outclassed(Group(), fast, slow), Is.False);
        fast["Wall"] = 200f;
        Assert.That(WGBalanceMath.Outclassed(Group(), slow, fast), Is.False, "as good against walls");
    }
}
