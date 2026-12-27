using System;
using System.Net;
using Content.Server._WG.JoinSteps;
using NUnit.Framework;

namespace Content.Tests._WG.JoinSteps;

/// <summary>The watch reaches the engine's limit when the engine does, and says so once.</summary>
[TestFixture]
[TestOf(typeof(RapidJoinWatch))]
public sealed class RapidJoinWatchTest
{
    private static readonly IPAddress One = IPAddress.Parse("192.0.2.1");
    private static readonly IPAddress Two = IPAddress.Parse("192.0.2.2");
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    private static bool Join(RapidJoinWatch watch, IPAddress address, double seconds)
    {
        return watch.Count(address, TimeSpan.FromSeconds(seconds), 3, Window, 1);
    }

    [Test]
    public void TheLastAcceptedJoinIsReportedOnce()
    {
        var watch = new RapidJoinWatch();
        Assert.That(Join(watch, One, 1), Is.False);
        Assert.That(Join(watch, One, 2), Is.False);
        Assert.That(Join(watch, Two, 3), Is.False, "addresses are counted apart");
        Assert.That(Join(watch, One, 4), Is.True);
    }

    [Test]
    public void JoinsAreForgottenWithTime()
    {
        var watch = new RapidJoinWatch();
        Join(watch, One, 1);
        Join(watch, One, 2);
        Assert.That(Join(watch, One, 61), Is.False, "one join should have been forgotten");
        Assert.That(Join(watch, One, 62), Is.True);
        Assert.That(Join(watch, One, 121), Is.True, "back at the limit after a pause");
        Assert.That(Join(watch, One, 10000), Is.False);
    }

    [Test]
    public void NoLimitReportsNothing()
    {
        var watch = new RapidJoinWatch();
        for (var i = 0; i < 20; i++)
        {
            Assert.That(watch.Count(One, TimeSpan.Zero, 0, Window, 1), Is.False);
        }
    }
}
