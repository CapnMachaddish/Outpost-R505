using System;
using Content.Server._WG.GhostEvents;
using Content.Shared._WG.GhostEvents;
using NUnit.Framework;

namespace Content.Tests._WG.GhostEvents;

/// <summary>What makes one live event worth more than another, and what age does to it.</summary>
[TestFixture]
[TestOf(typeof(WGLiveInterest))]
public sealed class WGLiveInterestTest
{
    private static float Of(WGLiveEventUrgency urgency, WGLiveEventStakes stakes = default, double minutes = 0, WGLiveEventKind kind = WGLiveEventKind.Fight)
    {
        return WGLiveInterest.Of(urgency, kind, stakes, TimeSpan.FromMinutes(minutes));
    }

    [Test]
    public void MoreAtStakeIsWorthMore()
    {
        var bare = Of(WGLiveEventUrgency.Notable);
        Assert.Multiple(() =>
        {
            Assert.That(Of(WGLiveEventUrgency.Urgent), Is.GreaterThan(bare));
            Assert.That(Of(WGLiveEventUrgency.Notable, new WGLiveEventStakes(People: 4)), Is.GreaterThan(bare));
            Assert.That(Of(WGLiveEventUrgency.Notable, new WGLiveEventStakes(Downed: 1)), Is.GreaterThan(bare));
            Assert.That(Of(WGLiveEventUrgency.Notable, new WGLiveEventStakes(Ships: 3)), Is.GreaterThan(Of(WGLiveEventUrgency.Notable, new WGLiveEventStakes(Ships: 2))));
        });
    }

    [Test]
    public void InterestFallsWithTimeButNotToNothing()
    {
        var before = float.MaxValue;
        foreach (var minutes in new[] { 0d, 2d, 5d, 15d })
        {
            var now = Of(WGLiveEventUrgency.Urgent, minutes: minutes);
            Assert.That(now, Is.LessThan(before), $"After {minutes} minutes.");
            before = now;
        }

        Assert.That(Of(WGLiveEventUrgency.Urgent, minutes: 600), Is.GreaterThan(Of(WGLiveEventUrgency.Urgent) / 2));
    }

    [Test]
    public void TheBiggestQuietCrowdIsWorthLessThanAnythingHappening()
    {
        Assert.That(Of(WGLiveEventUrgency.Quiet, new WGLiveEventStakes(People: 150)), Is.LessThan(Of(WGLiveEventUrgency.Notable, minutes: 600)));
    }

    [Test]
    public void ABombDoesNotGetDull()
    {
        var armed = WGLiveInterest.Of(WGLiveEventUrgency.Urgent, WGLiveEventKind.Nuclear, default, null);
        Assert.That(armed, Is.GreaterThan(Of(WGLiveEventUrgency.Urgent, new WGLiveEventStakes(People: 4))));
    }
}
