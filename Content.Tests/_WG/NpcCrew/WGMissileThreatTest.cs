using System.Numerics;
using Content.Server._WG.NpcCrew;
using NUnit.Framework;

namespace Content.Tests._WG.NpcCrew;

/// <summary>Checks which missiles in flight a hull of 20 m counts as headed for it.</summary>
[TestFixture]
[TestOf(typeof(WGMissileThreat))]
public sealed class WGMissileThreatTest
{
    private static float? Impact(Vector2 offset, Vector2 velocity, bool locked = false) => WGMissileThreat.Impact(offset, velocity, 20f, locked);

    [Test]
    public void AMissileOnCourseForTheHullIsAThreat()
    {
        Assert.That(Impact(new Vector2(1020f, 0f), new Vector2(-200f, 0f)), Is.EqualTo(5f).Within(0.01f));
        Assert.That(Impact(new Vector2(1020f, 0f), new Vector2(200f, 0f)), Is.Null, "One flying away is not.");
        Assert.That(Impact(new Vector2(1020f, 0f), new Vector2(-150f, 60f)), Is.Null, "Nor one that will pass wide.");
        Assert.That(Impact(new Vector2(1020f, 0f), new Vector2(-50f, 0f)), Is.Null, "Nor one still a long way off in time.");
    }

    [Test]
    public void AMissileLockedOnTheHullIsAThreatWhicheverWayItPoints()
    {
        Assert.That(Impact(new Vector2(500f, 0f), new Vector2(0f, 200f), locked: true), Is.Not.Null);
        Assert.That(Impact(new Vector2(4000f, 0f), new Vector2(-200f, 0f), locked: true), Is.Null, "But not before it is near.");
        Assert.That(Impact(new Vector2(500f, 0f), new Vector2(-200f, 0f), locked: true),
            Is.LessThan(Impact(new Vector2(900f, 0f), new Vector2(-200f, 0f), locked: true)), "The nearer is the more pressing.");
    }
}
