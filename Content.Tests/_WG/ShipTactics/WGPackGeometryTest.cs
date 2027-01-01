using System;
using System.Numerics;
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
    public void AFailingPlayIsGivenUp()
    {
        Assert.That(WGPackGeometry.Failing(1f, 0.75f, 0.2f), Is.True, "A lone ship's shield going down is reason enough.");
        Assert.That(WGPackGeometry.Failing(1f, 0.94f, 0.2f), Is.False, "One shield of four is not.");
        Assert.That(WGPackGeometry.Failing(1f, 0f, 0f), Is.False, "A doctrine that never gives up a play.");
    }

    [Test]
    public void OutgunnedShipsKeepTheirDistanceUntilTheOddsEaseWell()
    {
        Assert.That(WGPackGeometry.Outgunned(4f, 6f, 1.5f, false), Is.False);
        Assert.That(WGPackGeometry.Outgunned(4f, 7f, 1.5f, false), Is.True);
        Assert.That(WGPackGeometry.Outgunned(4f, 5.5f, 1.5f, true), Is.True, "Slightly better odds do not send them back in.");
        Assert.That(WGPackGeometry.Outgunned(4f, 4f, 1.5f, true), Is.False);
        Assert.That(WGPackGeometry.Outgunned(1f, 50f, 0f, false), Is.False, "A doctrine that never minds.");
    }

    [Test]
    public void AShipKnowsWhenItIsOutrangedAndWhetherItIsClosing()
    {
        Assert.That(WGPackGeometry.Outranged(2000f, 600f), Is.True);
        Assert.That(WGPackGeometry.Outranged(630f, 600f), Is.False, "At the edge of its reach it can still answer.");
        Assert.That(WGPackGeometry.Outranged(2000f, 0f), Is.False, "Not when nobody has measured its guns.");

        Assert.That(WGPackGeometry.Gaining(2600f, 2200f, 600f), Is.True);
        Assert.That(WGPackGeometry.Gaining(2600f, 2500f, 600f), Is.False);

        Assert.That(WGPackGeometry.Clear(3000f, 2000f), Is.EqualTo(3450f).Within(1f), "Out past the attacker's guns.");
        Assert.That(WGPackGeometry.Clear(0f, 2000f), Is.EqualTo(2300f).Within(1f), "Or past where it was hit, with nothing known of them.");
        Assert.That(WGPackGeometry.Clear(3000f, 6000f), Is.EqualTo(6000f), "Never nearer than it is.");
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

    [Test]
    public void APincerPutsItsWingsOnOppositeSidesAndLaterPairsFurtherBehind()
    {
        const float axis = 0.7f;
        var first = WGPackGeometry.Direction(WGPackGeometry.PincerBearing(axis, 0));
        var second = WGPackGeometry.Direction(WGPackGeometry.PincerBearing(axis, 1));
        var own = WGPackGeometry.Direction(axis);
        var across = new Vector2(-own.Y, own.X);

        Assert.That(Vector2.Dot(first, across) * Vector2.Dot(second, across), Is.LessThan(0f), "The two wings flank the target.");
        Assert.That(Vector2.Dot(first, own), Is.LessThan(0f), "A wing sits past the target, not on the pack's own side.");
        Assert.That(Vector2.Dot(WGPackGeometry.Direction(WGPackGeometry.PincerBearing(axis, 2)), own), Is.LessThan(Vector2.Dot(first, own)),
            "The second ship of a wing closes the far side.");
    }

    [Test]
    public void LineShipsAbreastStandTheirSpacingApartAboutTheBearing()
    {
        const float bearing = 1.1f;
        var left = WGPackGeometry.Abreast(bearing, 600f, 0, 2, WGPackGeometry.LineSpacing);
        var right = WGPackGeometry.Abreast(bearing, 600f, 1, 2, WGPackGeometry.LineSpacing);
        Assert.That((left - right).Length(), Is.EqualTo(WGPackGeometry.LineSpacing).Within(0.01f));
        Assert.That(((left + right) / 2f - WGPackGeometry.Direction(bearing) * 600f).Length(), Is.LessThan(0.01f));
        Assert.That((WGPackGeometry.Abreast(bearing, 600f, 0, 1, WGPackGeometry.LineSpacing) - WGPackGeometry.Direction(bearing) * 600f).Length(),
            Is.LessThan(0.01f), "One ship holds the bearing itself.");
    }

    [Test]
    public void AFanIsCentredOnItsBearing()
    {
        var bearings = new[] { WGPackGeometry.Fan(2f, 0, 3, 0.4f), WGPackGeometry.Fan(2f, 1, 3, 0.4f), WGPackGeometry.Fan(2f, 2, 3, 0.4f) };
        Assert.That(bearings, Is.EqualTo(new[] { 1.6f, 2f, 2.4f }).Within(0.001f));
    }

    [Test]
    public void ARememberedHeadingTurnsTheShortWayAndNoFasterThanItsStep()
    {
        Assert.That(WGPackGeometry.Turn(0f, 1f, 0.15f), Is.EqualTo(0.15f).Within(0.001f));
        Assert.That(WGPackGeometry.Turn(0f, 0.1f, 0.15f), Is.EqualTo(0.1f).Within(0.001f));
        Assert.That(WGPackGeometry.Turn(0.1f, MathF.Tau - 0.1f, 0.15f), Is.EqualTo(-0.05f).Within(0.001f), "Across zero is the short way.");
    }

    [Test]
    public void AScreenHoldsShortOfTheShipItGuardsAndOffTheThreat()
    {
        var far = WGPackGeometry.Screen(new Vector2(1000f, 0f), 300f);
        Assert.That(far.X, Is.EqualTo(1000f - WGPackGeometry.ScreenGap).Within(0.01f));
        Assert.That(far.Y, Is.EqualTo(0f).Within(0.01f));

        var near = WGPackGeometry.Screen(new Vector2(300f, 0f), 300f);
        Assert.That(near.X, Is.InRange(150f, 300f), "Too close for the gap, it still keeps off the threat and before the guarded ship.");
        Assert.That(WGPackGeometry.Screen(Vector2.Zero, 300f), Is.EqualTo(Vector2.Zero));
    }

    [Test]
    public void OneWolfAlwaysStaysOnARunner()
    {
        Assert.That(WGPackGeometry.Blockers(3, 0.34f), Is.EqualTo(2));
        Assert.That(WGPackGeometry.Blockers(2, 0.9f), Is.EqualTo(1));
        Assert.That(WGPackGeometry.Blockers(1, 1f), Is.EqualTo(0));
        Assert.That(WGPackGeometry.Blockers(4, 0f), Is.EqualTo(0));
    }

    [Test]
    public void APackGivingGroundSwapsItsHalves()
    {
        Assert.That(WGPackGeometry.FallsBack(0, 0), Is.Not.EqualTo(WGPackGeometry.FallsBack(1, 0)));
        Assert.That(WGPackGeometry.FallsBack(0, 1), Is.Not.EqualTo(WGPackGeometry.FallsBack(0, 0)), "The next turn the other half falls back.");
    }

    [Test]
    public void StrengthCountsLossesAgainstTheMostShipsThePackHad()
    {
        Assert.That(WGPackGeometry.Strength(3f, 3), Is.EqualTo(1f));
        Assert.That(WGPackGeometry.Strength(1.5f, 3), Is.EqualTo(0.5f).Within(0.001f), "Two fit ships lost of three, or all three half gone.");
        Assert.That(WGPackGeometry.Strength(1f, 0), Is.EqualTo(0f));
    }

    [Test]
    public void AWeightedPickSkipsWhatHasNoWeight()
    {
        var weights = new[] { 0f, 2f, 0f, 1f };
        Assert.That(WGPackGeometry.Pick(weights, 0f), Is.EqualTo(1));
        Assert.That(WGPackGeometry.Pick(weights, 0.5f), Is.EqualTo(1));
        Assert.That(WGPackGeometry.Pick(weights, 0.9f), Is.EqualTo(3));
        Assert.That(WGPackGeometry.Pick(weights, 1f), Is.EqualTo(3));
        Assert.That(WGPackGeometry.Pick(new[] { 0f, 0f }, 0.5f), Is.EqualTo(-1));
    }

    [Test]
    public void TemperMovesTheHullShareAShipFallsBackUnder()
    {
        Assert.That(WGPackGeometry.WithdrawAt(WGTacticTemper.Steady, 0.7f), Is.EqualTo(0.7f));
        Assert.That(WGPackGeometry.WithdrawAt(WGTacticTemper.Cautious, 0.7f), Is.GreaterThan(0.7f));
        Assert.That(WGPackGeometry.WithdrawAt(WGTacticTemper.Aggressive, 0.7f), Is.LessThan(0.7f));
        Assert.That(WGPackGeometry.WithdrawAt(WGTacticTemper.Reckless, 0.7f), Is.EqualTo(0f), "A reckless crew never falls back.");
        Assert.That(WGPackGeometry.WithdrawAt(WGTacticTemper.Cautious, 0f), Is.EqualTo(0f), "A doctrine that never falls back makes no exception.");
    }

    [Test]
    public void HullOverAVitalIsMeasuredToTheEdgeAShotComesIn()
    {
        var (min, max) = (new Vector2(-10f, -4f), new Vector2(10f, 4f));
        var helm = new Vector2(8f, 0f);
        Assert.That(WGPackGeometry.Depth(helm, new Vector2(1f, 0f), min, max), Is.EqualTo(2f).Within(0.001f), "The bow is thin over a helm in the bow.");
        Assert.That(WGPackGeometry.Depth(helm, new Vector2(-1f, 0f), min, max), Is.EqualTo(18f).Within(0.001f));
        Assert.That(WGPackGeometry.Depth(helm, new Vector2(0f, 1f), min, max), Is.EqualTo(4f).Within(0.001f));
        Assert.That(WGPackGeometry.Depth(new Vector2(20f, 0f), new Vector2(1f, 0f), min, max), Is.EqualTo(0f), "A point outside the hull has none over it.");
    }

    [Test]
    public void AShipShowsItsGunsThenItsArmourAndTurnsAShotUpSideAway()
    {
        // Four sides: both broadsides armed alike, bow and stern bare.
        var guns = new[] { 0, 4, 0, 4 };
        var even = new[] { 0.5f, 0.5f, 0.5f, 0.5f };
        var none = new float[4];

        Assert.That(WGPackGeometry.Face(guns, even, none, 1f, 0.6f, 1.2f, -1), Is.EqualTo(1), "Of equal sides the first is taken.");
        Assert.That(WGPackGeometry.Face(guns, new[] { 0.5f, 0.2f, 0.5f, 0.8f }, none, 1f, 0.6f, 1.2f, -1), Is.EqualTo(3),
            "The broadside with more hull over the vitals is shown.");
        Assert.That(WGPackGeometry.Face(guns, even, new[] { 0f, 6f, 0f, 0f }, 1f, 0.6f, 1.2f, 1), Is.EqualTo(3),
            "A broadside shot up is turned away for the other.");
        Assert.That(WGPackGeometry.Face(guns, even, new[] { 0f, 0.5f, 0f, 0f }, 1f, 0.6f, 1.2f, 1), Is.EqualTo(1),
            "A few hits are not worth the turn.");
        Assert.That(WGPackGeometry.Face(new[] { 0, 0, 0, 0 }, even, none, 1f, 0.6f, 1.2f, -1), Is.EqualTo(-1), "No side better than another.");
        Assert.That(WGPackGeometry.Face(guns, even, new[] { 0f, 6f, 0f, 6f }, 0.25f, 0.6f, 1.2f, 1), Is.EqualTo(0),
            "Falling back with both broadsides shot up, guns count for little and an undamaged end is shown.");
    }

    [Test]
    public void ABigHullThatDoesMoreDamageIsTheGreaterThreat()
    {
        var gunboat = WGPackGeometry.Threat(300f, 100, 0.75f);
        var cruiser = WGPackGeometry.Threat(300f, WGPackGeometry.LineTiles * 2, 0.75f);
        Assert.That(cruiser, Is.GreaterThan(gunboat), "Of two that did the same damage the bigger hull counts for more.");
        Assert.That(WGPackGeometry.Threat(900f, 100, 0.75f), Is.GreaterThan(cruiser), "Damage still tells: a small ship that does three times as much comes first.");
        Assert.That(WGPackGeometry.Threat(0f, 5000, 0.75f), Is.EqualTo(0f), "A big ship that has done no harm is no threat.");
        Assert.That(WGPackGeometry.Threat(300f, WGPackGeometry.LineTiles * 50, 0.75f),
            Is.EqualTo(WGPackGeometry.Threat(300f, WGPackGeometry.LineTiles * 3, 0.75f)), "Size counts up to three line hulls.");
        Assert.That(WGPackGeometry.Threat(300f, 5000, 0f), Is.EqualTo(300f), "A doctrine may leave size out.");
    }

    [Test]
    public void DefendersKeepTheirTargetUnlessAnotherIsClearlyTheGreaterThreat()
    {
        Assert.That(WGPackGeometry.TopThreat(new[] { 100f, 250f, 0f }, -1), Is.EqualTo(1), "With no target yet, the greatest.");
        Assert.That(WGPackGeometry.TopThreat(new[] { 100f, 120f }, 0), Is.EqualTo(0), "A little more is not worth the turn.");
        Assert.That(WGPackGeometry.TopThreat(new[] { 100f, 131f }, 0), Is.EqualTo(1));
        Assert.That(WGPackGeometry.TopThreat(new[] { 0f, 40f }, 0), Is.EqualTo(1), "A target that has stopped doing harm is left.");
        Assert.That(WGPackGeometry.TopThreat(new[] { 0f, 0f }, 0), Is.EqualTo(-1));
        Assert.That(WGPackGeometry.TopThreat(new float[0], -1), Is.EqualTo(-1));
    }

    [Test]
    public void AGuardOnlyLeavesItsPostForAnAttackerWithinItsArc()
    {
        var arc = 100f * MathF.PI / 180f;
        Assert.That(WGPackGeometry.InArc(0.5f, 0f, arc), Is.True);
        Assert.That(WGPackGeometry.InArc(-1.7f, 0f, arc), Is.True);
        Assert.That(WGPackGeometry.InArc(MathF.PI, 0f, arc), Is.False, "The far side of the hull is another guard's.");
        Assert.That(WGPackGeometry.InArc(-3f, 3f, arc), Is.True, "Bearings either side of half a turn are close together.");
        Assert.That(WGPackGeometry.Between(3f, -3f), Is.EqualTo(MathF.Tau - 6f).Within(0.001f));
    }

    [Test]
    public void GuardsStandAbreastInTheLineOfFire()
    {
        var north = new Vector2(0f, 2000f);
        var alone = WGPackGeometry.Interpose(north, 400f, 80f, 0, 1, 90f);
        Assert.That(alone.X, Is.EqualTo(0f).Within(0.01f));
        Assert.That(alone.Y, Is.EqualTo(400f).Within(0.01f), "On the line to the attacker, at its own ring.");

        var (left, right) = (WGPackGeometry.Interpose(north, 400f, 80f, 0, 2, 90f), WGPackGeometry.Interpose(north, 400f, 80f, 1, 2, 90f));
        Assert.That(Vector2.Distance(left, right), Is.EqualTo(90f).Within(0.01f), "Two keep their spacing across the line.");
        Assert.That(Vector2.Distance((left + right) / 2f, alone), Is.LessThan(0.01f), "And the line passes between them.");

        var close = WGPackGeometry.Interpose(new Vector2(0f, 300f), 400f, 80f, 0, 1, 90f);
        Assert.That(close.Y, Is.EqualTo(180f).Within(0.01f), "An attacker inside the ring is met part of the way.");
        Assert.That(WGPackGeometry.Interpose(new Vector2(0f, 100f), 400f, 80f, 0, 1, 90f).Y, Is.EqualTo(80f).Within(0.01f),
            "But never nearer the defended hull than the hulls allow.");
        Assert.That(WGPackGeometry.Interpose(Vector2.Zero, 400f, 80f, 0, 1, 90f), Is.EqualTo(Vector2.Zero));
    }
}
