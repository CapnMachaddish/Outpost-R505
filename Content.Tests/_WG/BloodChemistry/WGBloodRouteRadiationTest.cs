using Content.Shared._WG.BloodChemistry;
using NUnit.Framework;

namespace Content.Tests._WG.BloodChemistry;

/// <summary>The radiation route holds for any dose that reaches a body, and for a set minimum only from that dose up.</summary>
[TestFixture]
[TestOf(typeof(WGBloodRouteRadiation))]
public sealed class WGBloodRouteRadiationTest
{
    // 0.05 is a dose a blocking container has cut below the radiation system's own 0.1 cutoff.
    [TestCase(0f, false)]
    [TestCase(0.05f, true)]
    [TestCase(0.1f, true)]
    [TestCase(3f, true)]
    public void AnyDoseHoldsByDefault(float rads, bool holds)
    {
        Assert.That(new WGBloodRouteRadiation().Holds(rads), Is.EqualTo(holds));
    }

    [TestCase(0f, false)]
    [TestCase(0.05f, false)]
    [TestCase(0.1f, true)]
    public void SetMinimumIsKept(float rads, bool holds)
    {
        Assert.That(new WGBloodRouteRadiation { Min = 0.1f }.Holds(rads), Is.EqualTo(holds));
    }
}
