using System;
using Content.Server._WG.ShipTactics;
using NUnit.Framework;

namespace Content.Tests._WG.ShipTactics;

/// <summary>Checks a pack's roles, rings, radii and spacing: the arithmetic behind how NPC ships fight together.</summary>
[TestFixture]
[TestOf(typeof(WGPackGeometry))]
public sealed class WGPackGeometryTest
{
    [Test]
    public void SmallHullsAreWolvesAndLargeOnesHoldTheLine()
    {
        Assert.That(WGPackGeometry.Role(160), Is.EqualTo(WGTacticRole.Wolf));
        Assert.That(WGPackGeometry.Role(WGPackGeometry.LineTiles - 1), Is.EqualTo(WGTacticRole.Wolf));
        Assert.That(WGPackGeometry.Role(WGPackGeometry.LineTiles), Is.EqualTo(WGTacticRole.Line));
    }

    [Test]
    public void TwoWolvesShareARingAndMoreSplitIntoTwoThatTurnAgainstEachOther()
    {
        Assert.That(WGPackGeometry.Ring(0, 2), Is.EqualTo(0));
        Assert.That(WGPackGeometry.Ring(1, 2), Is.EqualTo(0));
        Assert.That(new[] { WGPackGeometry.Ring(0, 3), WGPackGeometry.Ring(1, 3), WGPackGeometry.Ring(2, 3) }, Is.EqualTo(new[] { 0, 1, 0 }));

        Assert.That(WGPackGeometry.Clockwise(WGTacticRole.Wolf, 0), Is.False);
        Assert.That(WGPackGeometry.Clockwise(WGTacticRole.Wolf, 1), Is.True);
        Assert.That(WGPackGeometry.Clockwise(WGTacticRole.Line, 0), Is.True, "A line ship circles against the inner ring.");
    }

    [Test]
    public void EachStanceHasItsDistance()
    {
        const float ring = 250f;
        var inner = WGPackGeometry.Radius(WGTacticRole.Wolf, WGTacticStance.Ring, 0, ring, 0f);
        var outer = WGPackGeometry.Radius(WGTacticRole.Wolf, WGTacticStance.Ring, 1, ring, 0f);
        var run = WGPackGeometry.Radius(WGTacticRole.Wolf, WGTacticStance.Run, 0, ring, 0f);
        var back = WGPackGeometry.Radius(WGTacticRole.Wolf, WGTacticStance.Withdraw, 0, ring, 0f);
        var line = WGPackGeometry.Radius(WGTacticRole.Line, WGTacticStance.Ring, 0, ring, 0f);

        Assert.That(inner, Is.EqualTo(ring));
        Assert.That(outer, Is.GreaterThan(inner));
        Assert.That(run, Is.LessThan(inner), "A run cuts inside the ring.");
        Assert.That(back, Is.GreaterThan(outer), "A hurt ship falls back past both rings.");
        Assert.That(line, Is.InRange(WGPackGeometry.StandOffMin, WGPackGeometry.StandOffMax));
        Assert.That(line, Is.GreaterThan(outer), "A line ship stands off outside the wolves.");
    }

    [Test]
    public void NoStanceThatShootsLeavesTheGunsOutOfReach()
    {
        const float reach = 400f;
        var line = WGPackGeometry.Radius(WGTacticRole.Line, WGTacticStance.Ring, 0, 300f, reach);
        Assert.That(line, Is.EqualTo(reach * WGPackGeometry.ReachShare).Within(0.01f));

        var back = WGPackGeometry.Radius(WGTacticRole.Wolf, WGTacticStance.Withdraw, 0, 300f, reach);
        Assert.That(back, Is.GreaterThan(reach), "A ship that has fallen back is not there to shoot.");
    }

    [Test]
    public void ShortGunsDrawBothRingsInWithoutMergingThem()
    {
        const float reach = 500f;
        var limit = reach * WGPackGeometry.ReachShare;
        var inner = WGPackGeometry.Radius(WGTacticRole.Wolf, WGTacticStance.Ring, 0, 350f, reach);
        var outer = WGPackGeometry.Radius(WGTacticRole.Wolf, WGTacticStance.Ring, 1, 350f, reach);

        Assert.That(outer, Is.LessThanOrEqualTo(limit + 0.01f), "The outer ring keeps the target under its guns.");
        Assert.That(outer / inner, Is.EqualTo(WGPackGeometry.OuterRing).Within(0.001f),
            "The rings turn against each other, so they keep apart.");
    }

    [Test]
    public void LineShipsStandOutsideAWideOrderedRing()
    {
        const float ring = 600f;
        var outer = WGPackGeometry.Radius(WGTacticRole.Wolf, WGTacticStance.Ring, 1, ring, 0f);
        var line = WGPackGeometry.Radius(WGTacticRole.Line, WGTacticStance.Ring, 0, ring, 0f);
        Assert.That(line, Is.GreaterThan(outer), "An order's wide ring does not put the wolves outside the line ships.");
    }

    [Test]
    public void WolvesCloseInOnceTheTargetCannotRun()
    {
        var free = WGPackGeometry.Radius(WGTacticRole.Wolf, WGTacticStance.Ring, 0, 300f, 0f);
        var crippled = WGPackGeometry.Radius(WGTacticRole.Wolf, WGTacticStance.Ring, 0, 300f, 0f, crippled: true);
        Assert.That(crippled, Is.EqualTo(free * WGPackGeometry.CloseIn).Within(0.01f));
    }

    [Test]
    public void ShipsOfARingSpreadToEvenGaps()
    {
        // Three ships bunched within a quarter turn, counter-clockwise ring.
        var bearings = new[] { 0f, 0.4f, 0.8f };
        var gaps = WGPackGeometry.Gaps(bearings, clockwise: false);

        // The leader has the open ring ahead and speeds up; the trailer has it behind and slows down.
        Assert.That(WGPackGeometry.Pace(gaps[2].Ahead, gaps[2].Behind, 3), Is.GreaterThan(1f));
        Assert.That(WGPackGeometry.Pace(gaps[0].Ahead, gaps[0].Behind, 3), Is.LessThan(1f));
        Assert.That(WGPackGeometry.Pace(gaps[1].Ahead, gaps[1].Behind, 3), Is.EqualTo(1f).Within(0.001f));

        // Turning the other way, ahead and behind swap.
        var reversed = WGPackGeometry.Gaps(bearings, clockwise: true);
        Assert.That(WGPackGeometry.Pace(reversed[0].Ahead, reversed[0].Behind, 3), Is.GreaterThan(1f));
        Assert.That(WGPackGeometry.Pace(reversed[2].Ahead, reversed[2].Behind, 3), Is.LessThan(1f));
    }

    [Test]
    public void EvenlySpacedShipsKeepTheirPace()
    {
        var third = MathF.Tau / 3f;
        var gaps = WGPackGeometry.Gaps(new[] { 0f, third, 2f * third }, clockwise: false);
        foreach (var (ahead, behind) in gaps)
        {
            Assert.That(ahead, Is.EqualTo(third).Within(0.001f));
            Assert.That(WGPackGeometry.Pace(ahead, behind, 3), Is.EqualTo(1f).Within(0.001f));
        }

        Assert.That(WGPackGeometry.Pace(1f, 5f, 1), Is.EqualTo(1f), "A ship alone on its ring flies at its own speed.");
    }
}
