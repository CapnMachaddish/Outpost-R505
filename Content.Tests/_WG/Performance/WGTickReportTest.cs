using System;
using Content.Server._WG.Dormancy;
using Content.Server._WG.Performance;
using Content.Shared._WG.Performance;
using NUnit.Framework;

namespace Content.Tests._WG.Performance;

/// <summary>Checks the line a slow tick is logged with, and the commit read for <c>wg_build_info</c>.</summary>
[TestFixture]
[TestOf(typeof(WGTickWatchSystem))]
public sealed class WGTickReportTest
{
    private static readonly DateTime When = new(2026, 12, 18, 11, 18, 16, 250, DateTimeKind.Utc);

    [Test]
    public void SaysWhenWhereAndWhatWorstFirst()
    {
        var line = WGTickWatchSystem.Report(900, When, "round 522 InRound", 253.4,
            [("PhysicsSystem", 20), ("engine GameState", 140), ("HTNSystem", 0.4)], ("Input Use", 31), 12, 67, 426000, 3);

        Assert.That(line, Is.EqualTo("Slow tick 900 at 2026-12-18T11:18:16.250Z, round 522 InRound: 253 ms " +
                                     "(engine GameState 140, PhysicsSystem 20); slowest client message Input Use 31; " +
                                     "GC paused 12; 67 players, 426000 entities; 3 more since the last one written."));
    }

    [Test]
    public void LeavesOutWhatDidNotHappen()
    {
        var line = WGTickWatchSystem.Report(1, When, "round 1 PreRoundLobby", 120, [("engine Inputs", 120)], null, 0, 0, 10, 0);

        Assert.That(line, Does.EndWith("120 ms (engine Inputs 120); 0 players, 10 entities."));
    }

    [Test]
    public void SaysWhatTheMagnetsDid()
    {
        var cost = new WGMagnetCost
        {
            Ms = 135, Magnets = 4, Found = 900, Taken = 15, LookupMs = 5, InsertMs = 120, SlowestMs = 128, SlowestFound = 800,
        };
        var line = WGTickWatchSystem.Report(1, When, "round 531 InRound", 170, [("MagnetPickupSystem", 135)], null, 0, 90, 10, 0,
            WGTickWatchSystem.MagnetReport(cost, "an ore bag"));

        Assert.That(line, Does.EndWith("(MagnetPickupSystem 135); magnets 135: 4 looked, found 900 in 5, took 15 in 120, " +
                                       "slowest 128 over 800 things at an ore bag; 90 players, 10 entities."));
    }

    [TestCase("1.0.0+4fd2c1a", "4fd2c1a")]
    [TestCase("1.0.0", "")]
    [TestCase(null, "")]
    public void CommitInVersion(string version, string commit)
    {
        Assert.That(WGBuildInfoSystem.CommitIn(version), Is.EqualTo(commit));
    }
}
