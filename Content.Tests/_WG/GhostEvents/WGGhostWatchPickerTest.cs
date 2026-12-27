#nullable enable
using System;
using Content.Client._WG.GhostEvents;
using Content.Shared._WG.GhostEvents;
using NUnit.Framework;

namespace Content.Tests._WG.GhostEvents;

/// <summary>What the auto-observer watches, for how long, and what makes it leave.</summary>
[TestFixture]
[TestOf(typeof(WGGhostWatchPicker))]
public sealed class WGGhostWatchPickerTest
{
    private const int All = -1;

    private static WGGhostWatchRow Row(string key, float interest, WGLiveEventUrgency urgency = WGLiveEventUrgency.Notable,
        WGLiveEventKind kind = WGLiveEventKind.Fight)
    {
        return new WGGhostWatchRow { Key = key, Title = key, Interest = interest, Urgency = urgency, Kind = kind };
    }

    private static string? Pick(WGGhostWatchPicker picker, double seconds, params WGGhostWatchRow[] rows)
    {
        return picker.Pick(rows, All, TimeSpan.FromSeconds(seconds))?.Key;
    }

    [Test]
    public void TheMostInterestingComesFirst()
    {
        Assert.That(Pick(new WGGhostWatchPicker(), 0, Row("a", 40), Row("b", 60), Row("c", 50)), Is.EqualTo("b"));
        Assert.That(Pick(new WGGhostWatchPicker(), 0), Is.Null);
    }

    [Test]
    public void ItStaysAWhileUnlessSomethingFarBetterComesUp()
    {
        var picker = new WGGhostWatchPicker();
        Pick(picker, 0, Row("a", 40));
        Assert.That(Pick(picker, 10, Row("a", 40), Row("b", 60)), Is.EqualTo("a"), "It left for something only a little better.");
        Assert.That(Pick(picker, 15, Row("a", 40), Row("b", 90)), Is.EqualTo("a"), "It cut its stay short for something that isn't urgent.");
        Assert.That(Pick(picker, 20, Row("a", 40), Row("b", 90, WGLiveEventUrgency.Urgent)), Is.EqualTo("b"));
    }

    [Test]
    public void ItGoesOnAndDoesNotComeStraightBack()
    {
        var picker = new WGGhostWatchPicker();
        var rows = new[] { Row("a", 60), Row("b", 50) };
        Assert.That(Pick(picker, 0, rows), Is.EqualTo("a"));

        var leftAt = 0;
        for (var at = 5; at <= 120 && leftAt == 0; at += 5)
        {
            if (Pick(picker, at, rows) == "b")
                leftAt = at;
        }

        Assert.That(leftAt, Is.GreaterThanOrEqualTo(25).And.LessThanOrEqualTo(95), "It never moved on, or did so at once.");
        for (var after = 5; after <= 25; after += 5)
        {
            Assert.That(Pick(picker, leftAt + after, rows), Is.EqualTo("b"), $"It jumped back after {after} s.");
        }
    }

    [Test]
    public void QuietThingsAreForWhenNothingElseGoesOn()
    {
        var picker = new WGGhostWatchPicker();
        var station = Row("station", 20, WGLiveEventUrgency.Quiet, WGLiveEventKind.Crowd);
        Assert.That(Pick(picker, 0, station), Is.EqualTo("station"));
        Assert.That(Pick(picker, 5, station, Row("fight", 30)), Is.EqualTo("fight"));

        // However long it has watched the fight.
        Assert.That(Pick(picker, 600, station, Row("fight", 24)), Is.EqualTo("fight"));
        Assert.That(Pick(picker, 605, station), Is.EqualTo("station"), "The fight is over.");
    }

    [Test]
    public void OnlyTheKindsThePlayerWants()
    {
        var picker = new WGGhostWatchPicker();
        var rows = new[] { Row("fight", 90), Row("reactor", 40, kind: WGLiveEventKind.Hazard) };
        Assert.That(picker.Pick(rows, 1 << (int) WGLiveEventKind.Hazard, TimeSpan.Zero)?.Key, Is.EqualTo("reactor"));
        Assert.That(picker.Pick(rows, 0, TimeSpan.FromSeconds(5)), Is.Null);
    }

    [Test]
    public void WhatCouldNotBeReachedIsLeftOutForAWhile()
    {
        var picker = new WGGhostWatchPicker();
        var rows = new[] { Row("a", 60), Row("b", 40) };
        Pick(picker, 0, rows);
        picker.Fail(TimeSpan.FromSeconds(5));
        Assert.That(Pick(picker, 5, rows), Is.EqualTo("b"));
        Assert.That(Pick(picker, 70, Row("a", 60)), Is.EqualTo("a"));
    }
}
