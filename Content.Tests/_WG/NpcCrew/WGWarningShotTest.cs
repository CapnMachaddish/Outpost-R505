using System;
using System.Numerics;
using Content.Server._WG.NpcCrew.Systems;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.NpcCrew;

/// <summary>A warning shot passes its target's hull whichever side it is fired from (feedback 2083).</summary>
[TestFixture]
public sealed class WGWarningShotTest
{
    private static readonly Box2 Hull = new(-10f, -5f, 14f, 55f);

    [Test]
    public void ShotClearsTheHullFromEverySide([Range(0, 345, 15)] int degrees, [Values(120f, 300f, 600f)] float range)
    {
        var from = Hull.Center + Angle.FromDegrees(degrees).ToVec() * range;
        var aim = WGGunnerDutySystem.WarningShotAim(from, Hull);

        // The nearest the line of fire comes to the hull's centre, against its furthest corner.
        var line = Vector2.Normalize(aim - from);
        var toCentre = Hull.Center - from;
        var miss = MathF.Abs(line.X * toCentre.Y - line.Y * toCentre.X);
        Assert.That(miss, Is.GreaterThan(Hull.Size.Length() / 2f));
    }

    [Test]
    public void ShotFromOnTopOfTheTargetStillAimsClear()
    {
        var aim = WGGunnerDutySystem.WarningShotAim(Hull.Center, Hull);
        Assert.That((aim - Hull.Center).Length(), Is.GreaterThan(Hull.Size.Length() / 2f));
    }
}
