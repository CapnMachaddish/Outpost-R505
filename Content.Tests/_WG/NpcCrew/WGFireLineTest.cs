using System;
using System.Numerics;
using Content.Server._WG.NpcCrew;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.NpcCrew;

/// <summary>Checks when a friendly hull is in a ship gun's lane or its rounds' blast. The gun is at the origin and fires along X.</summary>
[TestFixture]
[TestOf(typeof(WGFireLine))]
public sealed class WGFireLineTest
{
    private static readonly Box2 Hull = new(-5f, -20f, 5f, 20f);

    private static bool Endangers(Vector2 friend, float target = 200f, float speed = 0f, float spread = 0f, Vector2 drift = default, float turn = 0f)
    {
        var world = Matrix3x2.CreateRotation(turn) * Matrix3x2.CreateTranslation(friend);
        return WGFireLine.Endangers(Vector2.Zero, new Vector2(target, 0f), speed, spread, Hull, world, drift);
    }

    [Test]
    public void AFriendInTheLaneIsEndangeredAndOneClearOfItIsNot()
    {
        Assert.That(Endangers(new Vector2(100f, 0f)), Is.True);
        Assert.That(Endangers(new Vector2(100f, 23f)), Is.True, "A near miss is no clean shot.");
        Assert.That(Endangers(new Vector2(100f, 30f)), Is.False);
        Assert.That(Endangers(new Vector2(-50f, 0f)), Is.False, "Behind the gun.");
        Assert.That(Endangers(new Vector2(200f + WGFireLine.Overshoot - 10f, 0f)), Is.True, "A miss carries on past the target.");
        Assert.That(Endangers(new Vector2(200f + WGFireLine.Overshoot + 40f, 0f)), Is.False, "A packmate across the ring does not silence the guns.");
    }

    [Test]
    public void TheHullIsMeasuredTheWayItLies()
    {
        Assert.That(Endangers(new Vector2(100f, 15f)), Is.True, "Its long side reaches the line.");
        Assert.That(Endangers(new Vector2(100f, 15f), turn: MathF.PI / 2f), Is.False, "Turned along the line it lies clear.");
    }

    [Test]
    public void AFriendBesideTheTargetIsInTheBlast()
    {
        Assert.That(Endangers(new Vector2(200f, 35f)), Is.True);
        Assert.That(Endangers(new Vector2(200f, 45f)), Is.False);
    }

    [Test]
    public void AFriendAboutToCrossTheLaneIsSeenComing()
    {
        // The round takes 2 s to come abreast of it, in which it covers 60 m.
        var friend = new Vector2(100f, -60f);
        Assert.That(Endangers(friend, speed: 50f), Is.False);
        Assert.That(Endangers(friend, speed: 50f, drift: new Vector2(0f, 30f)), Is.True);
        Assert.That(Endangers(friend, speed: 50f, drift: new Vector2(0f, -30f)), Is.False, "It is flying clear.");
        Assert.That(Endangers(friend, drift: new Vector2(0f, 30f)), Is.False, "A beam is through before it gets there.");
    }

    /// <summary>A friend closing on the gun as it crosses meets the round well before the round is abreast of where the friend was.</summary>
    [Test]
    public void AFriendIsSeenAtEveryMomentOfTheFlight()
    {
        var friend = new Vector2(100f, -60f);
        Assert.That(Endangers(friend, speed: 50f, drift: new Vector2(-50f, 70f)), Is.True);
        Assert.That(Endangers(friend, drift: new Vector2(-50f, 70f)), Is.False, "A beam is through before it gets there.");
    }

    [Test]
    public void AWildGunNeedsAWiderLane()
    {
        var friend = new Vector2(150f, 32f);
        Assert.That(Endangers(friend), Is.False);
        Assert.That(Endangers(friend, spread: 0.1f), Is.True);
    }

    /// <summary>A friend drawing away is met further out than it is now, where the gun's spread is wider.</summary>
    [Test]
    public void TheSpreadIsMeasuredWhereTheRoundMeetsAMovingFriend()
    {
        var friend = new Vector2(100f, -60f);
        var drift = new Vector2(50f, 8f);
        Assert.That(Endangers(friend, target: 400f, speed: 100f, drift: drift), Is.False);
        Assert.That(Endangers(friend, target: 400f, speed: 100f, spread: 0.1f, drift: drift), Is.True);
        Assert.That(Endangers(friend, target: 400f, spread: 0.1f, drift: drift), Is.False, "A beam is through before it gets there.");
    }

    /// <summary>A long hull lying along the line of fire is measured at its far end, not at its middle.</summary>
    [Test]
    public void TheSpreadIsMeasuredAtTheHullsFarEnd()
    {
        Assert.That(Endangers(new Vector2(100f, 43f), spread: 0.3f, turn: MathF.PI / 2f), Is.True);
        Assert.That(Endangers(new Vector2(100f, 52f), spread: 0.3f, turn: MathF.PI / 2f), Is.False);
        var drift = new Vector2(50f, 8f);
        Assert.That(Endangers(new Vector2(100f, -55.5f), target: 400f, speed: 100f, spread: 0.1f, drift: drift, turn: MathF.PI / 2f), Is.True);
        Assert.That(Endangers(new Vector2(100f, -65f), target: 400f, speed: 100f, spread: 0.1f, drift: drift, turn: MathF.PI / 2f), Is.False);
    }

    [Test]
    public void TheAimLeadsAMovingTarget()
    {
        var target = new Vector2(100f, 0f);
        Assert.That(WGFireLine.Lead(Vector2.Zero, target, new Vector2(0f, 10f), 50f), Is.EqualTo(new Vector2(100f, 20f)));
        Assert.That(WGFireLine.Lead(Vector2.Zero, target, new Vector2(0f, 10f), 0f), Is.EqualTo(target), "A beam needs no lead.");
    }
}
