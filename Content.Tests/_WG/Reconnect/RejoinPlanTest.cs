using System;
using System.Collections.Generic;
using Content.Client._WG.Reconnect;
using NUnit.Framework;

namespace Content.Tests._WG.Reconnect;

/// <summary>Pauses, limits and the ends of the plan for rejoining.</summary>
[TestFixture]
[TestOf(typeof(RejoinPlan))]
public sealed class RejoinPlanTest
{
    private static TimeSpan Sec(double seconds) => TimeSpan.FromSeconds(seconds);

    [TestCase(RejoinCause.LostLine)]
    [TestCase(RejoinCause.Restart)]
    public void PausesGrowAndEnd(RejoinCause cause)
    {
        var plan = new RejoinPlan();
        var now = Sec(100);
        var pauses = new List<TimeSpan>();
        plan.Lost(cause, now, 0);

        while (plan.Active)
        {
            var pause = plan.Remaining(now)!.Value;
            pauses.Add(pause);
            Assert.That(plan.Update(now + pause - Sec(0.1)), Is.EqualTo(RejoinStep.None), "tried before the pause was over");

            now += pause;
            Assert.That(plan.Update(now), Is.EqualTo(RejoinStep.Connect));
            Assert.That(plan.Update(now), Is.EqualTo(RejoinStep.None), "one step came twice");
            plan.Failed(true, false, now, 0);
        }

        Assert.That(pauses, Has.Count.EqualTo(plan.MaxTries));
        Assert.That(pauses, Is.Ordered);
        Assert.That(pauses[^1], Is.GreaterThan(pauses[0]));
        Assert.That(plan.GaveUp, Is.True);
        Assert.That(plan.Update(now + Sec(10000)), Is.EqualTo(RejoinStep.None));
    }

    [Test]
    public void ThePauseIsSpreadOut()
    {
        var soonest = new RejoinPlan();
        var latest = new RejoinPlan();
        soonest.Lost(RejoinCause.Restart, Sec(0), 0);
        latest.Lost(RejoinCause.Restart, Sec(0), 1);

        Assert.That(latest.Remaining(Sec(0)), Is.EqualTo(soonest.Remaining(Sec(0)) * 2));
    }

    [Test]
    public void AnAnswerFromTheServerEndsThePlan()
    {
        var plan = new RejoinPlan();
        plan.Lost(RejoinCause.LostLine, Sec(0), 0);
        plan.Update(Sec(10));
        plan.Failed(false, false, Sec(11), 0);

        Assert.That(plan.Active, Is.False);
        Assert.That(plan.GaveUp, Is.False);
        Assert.That(plan.Update(Sec(1000)), Is.EqualTo(RejoinStep.None));
    }

    [Test]
    public void ThePlayersOwnFailedTryStartsNothing()
    {
        var plan = new RejoinPlan();
        plan.Failed(true, true, Sec(0), 0);
        Assert.That(plan.Active, Is.False);
    }

    [Test]
    public void APlayerInAHurryUsesUpATry()
    {
        var plan = new RejoinPlan();
        Assert.That(plan.Hurry(Sec(0)), Is.False, "there is nothing to hurry");

        plan.Lost(RejoinCause.Restart, Sec(0), 1);
        Assert.That(plan.Hurry(Sec(1)), Is.True);
        Assert.That(plan.Update(Sec(1)), Is.EqualTo(RejoinStep.Connect));
        Assert.That(plan.Hurry(Sec(2)), Is.False, "a try is already running");

        plan.Failed(true, false, Sec(16), 0);
        Assert.That(plan.Active, Is.True);
        Assert.That(plan.Tries, Is.EqualTo(1));
    }

    [Test]
    public void StopEndsThePlan()
    {
        var plan = new RejoinPlan();
        plan.Lost(RejoinCause.Restart, Sec(0), 0);
        plan.Stop();
        Assert.That(plan.Active, Is.False);
        Assert.That(plan.Update(Sec(1000)), Is.EqualTo(RejoinStep.None));
    }

    [Test]
    public void ARestartedServerIsJoinedThroughTheLauncherOnce()
    {
        var plan = new RejoinPlan();
        plan.Lost(RejoinCause.Restart, Sec(0), 0);
        Assert.That(plan.Update(Sec(20)), Is.EqualTo(RejoinStep.Connect));
        plan.Failed(false, true, Sec(21), 1);

        Assert.That(plan.Relaunching, Is.True);
        Assert.That(plan.Update(Sec(22)), Is.EqualTo(RejoinStep.None), "everybody would relaunch at once");
        Assert.That(plan.Update(Sec(60)), Is.EqualTo(RejoinStep.Relaunch));
        Assert.That(plan.Active, Is.False);
        Assert.That(plan.Update(Sec(1000)), Is.EqualTo(RejoinStep.None));
    }

    [Test]
    public void OnlyALongSessionGivesTheTriesBack()
    {
        var plan = new RejoinPlan();
        plan.Lost(RejoinCause.LostLine, Sec(0), 0);
        plan.Update(Sec(10));
        plan.Joined(Sec(12));
        Assert.That(plan.Active, Is.False);

        plan.Lost(RejoinCause.LostLine, Sec(20), 0);
        Assert.That(plan.Tries, Is.EqualTo(1), "a session of a few seconds is part of the same trouble");

        plan.Update(Sec(100));
        plan.Joined(Sec(101));
        plan.Lost(RejoinCause.LostLine, Sec(101) + RejoinPlan.Settled, 0);
        Assert.That(plan.Tries, Is.Zero);
    }
}
