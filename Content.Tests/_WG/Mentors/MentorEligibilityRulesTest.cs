using System;
using System.Linq;
using System.Text.Json.Nodes;
using Content.Server._WG.Mentors;
using Content.Server.Database;
using Content.Shared._WG.Mentors;
using NUnit.Framework;

namespace Content.Tests._WG.Mentors;

/// <summary>Who may apply to be a mentor, who is approved at once, and when a Trainee is promoted.</summary>
[TestFixture]
[TestOf(typeof(MentorEligibility))]
public sealed class MentorEligibilityRulesTest
{
    private static readonly DateTime Now = new(2026, 11, 21, 12, 0, 0, DateTimeKind.Utc);

    private static MentorRecord Clean()
    {
        return new MentorRecord { Playtime = TimeSpan.FromHours(100) };
    }

    [Test]
    public void HoursAreAHardLine()
    {
        var short1 = Clean();
        short1.Playtime = TimeSpan.FromHours(100) - TimeSpan.FromMinutes(1);

        Assert.Multiple(() =>
        {
            Assert.That(MentorEligibility.Check(short1, 100, Now).Blocks, Is.EqualTo(new[] { MentorBlock.Hours }));
            Assert.That(MentorEligibility.Check(Clean(), 100, Now).CanApply);
            Assert.That(MentorEligibility.Check(Clean(), 100, Now).Spotless);
        });
    }

    [Test]
    public void EachRecordCaseBlocks()
    {
        var banned = Clean();
        banned.ActiveBan = true;

        var mentorBanned = Clean();
        mentorBanned.MentorBanned = true;
        mentorBanned.MentorBanUntil = Now.AddDays(3);

        var permanent = Clean();
        permanent.MentorBanned = true;

        var recentBan = Clean();
        recentBan.RecentBans = 1;

        var seriousNote = Clean();
        seriousNote.SeriousNotes = 1;

        var waiting = Clean();
        waiting.ReapplyAfter = Now.AddDays(1);

        Assert.Multiple(() =>
        {
            Assert.That(MentorEligibility.Check(banned, 100, Now).Blocks, Does.Contain(MentorBlock.Ban));
            Assert.That(MentorEligibility.Check(mentorBanned, 100, Now).Blocks, Does.Contain(MentorBlock.MentorBan));
            Assert.That(MentorEligibility.Check(permanent, 100, Now).Blocks, Does.Contain(MentorBlock.MentorBan));
            Assert.That(MentorEligibility.Check(recentBan, 100, Now).Blocks, Does.Contain(MentorBlock.Record));
            Assert.That(MentorEligibility.Check(seriousNote, 100, Now).Blocks, Does.Contain(MentorBlock.Record));
            Assert.That(MentorEligibility.Check(waiting, 100, Now).Blocks, Does.Contain(MentorBlock.Reapply));
        });
    }

    [Test]
    public void PastDatesNoLongerBlock()
    {
        var expired = Clean();
        expired.MentorBanned = true;
        expired.MentorBanUntil = Now.AddMinutes(-1);
        expired.ReapplyAfter = Now.AddMinutes(-1);

        Assert.That(MentorEligibility.Check(expired, 100, Now).CanApply);
    }

    [Test]
    public void MinorNotesAndPastRevocationGoToReview()
    {
        var minor = Clean();
        minor.MinorNotes = 2;

        var revoked = Clean();
        revoked.RevokedBefore = true;

        Assert.Multiple(() =>
        {
            Assert.That(MentorEligibility.Check(minor, 100, Now).CanApply);
            Assert.That(MentorEligibility.Check(minor, 100, Now).Spotless, Is.False);
            Assert.That(MentorEligibility.Check(revoked, 100, Now).CanApply);
            Assert.That(MentorEligibility.Check(revoked, 100, Now).Spotless, Is.False);
        });
    }

    [Test]
    public void SecretNotesAndPardonsGoToReviewWithoutABlock()
    {
        var secret = Clean();
        secret.SecretNotes = 1;

        var pardoned = Clean();
        pardoned.PardonedBans = 1;

        var secretResult = MentorEligibility.Check(secret, 100, Now);
        Assert.Multiple(() =>
        {
            Assert.That(secretResult.CanApply, "A secret note never shows the player a block.");
            Assert.That(secretResult.Spotless, Is.False);
            Assert.That(secretResult.Concerns.Single().Kind, Is.EqualTo(MentorConcern.SecretNotes));
            Assert.That(MentorEligibility.Check(pardoned, 100, Now).CanApply);
            Assert.That(MentorEligibility.Check(pardoned, 100, Now).Spotless, Is.False);
        });
    }

    [Test]
    public void BansCountWhenInForceInsideTheWindow()
    {
        var cutoff = Now.AddDays(-90);
        Assert.Multiple(() =>
        {
            Assert.That(MentorEligibility.InWindow(Now.AddDays(-100), Now.AddDays(-5), null, cutoff),
                Is.EqualTo(MentorBanInWindow.Counts), "Placed before the window, ended inside it.");
            Assert.That(MentorEligibility.InWindow(Now.AddDays(-10), null, null, cutoff),
                Is.EqualTo(MentorBanInWindow.Counts), "Permanent.");
            Assert.That(MentorEligibility.InWindow(Now.AddDays(-200), Now.AddDays(-100), null, cutoff),
                Is.EqualTo(MentorBanInWindow.Outside), "Over before the window.");
            Assert.That(MentorEligibility.InWindow(Now.AddDays(-20), Now.AddDays(-10), Now.AddDays(-15), cutoff),
                Is.EqualTo(MentorBanInWindow.Pardoned));
            Assert.That(MentorEligibility.InWindow(Now.AddDays(-200), null, Now.AddDays(-100), cutoff),
                Is.EqualTo(MentorBanInWindow.Outside), "Pardoned before the window.");
        });
    }

    [Test]
    public void ConcernsSurviveTheStoredSummary()
    {
        var record = Clean();
        record.MinorNotes = 2;
        record.RevokedBefore = true;

        var summary = MentorEligibility.Summary(record, MentorEligibility.Check(record, 100, Now));
        var concerns = MentorEligibility.ReadConcerns(JsonNode.Parse(summary));
        Assert.Multiple(() =>
        {
            Assert.That(concerns.Select(c => c.Kind), Is.EqualTo(new[] { MentorConcern.MinorNotes, MentorConcern.RevokedBefore }));
            Assert.That(concerns[0].Count, Is.EqualTo(2));
        });
    }

    [Test]
    public void SkippedRequirementsAreStoredOnlyForStaff()
    {
        var record = Clean();
        record.Playtime = TimeSpan.Zero;
        var result = MentorEligibility.Check(record, 100, Now);
        var met = Clean();
        var metResult = MentorEligibility.Check(met, 100, Now);

        bool Skipped(string summary) => MentorEligibility.RequirementsSkipped(JsonNode.Parse(summary));

        Assert.Multiple(() =>
        {
            Assert.That(Skipped(MentorEligibility.Summary(record, result)), Is.False);
            Assert.That(Skipped(MentorEligibility.Summary(record, result, skipped: true)));
            Assert.That(Skipped(MentorEligibility.Summary(met, metResult, skipped: true)), Is.False,
                "Nothing to skip on a record that meets the requirements.");
        });
    }

    [Test]
    public void TraineeTimeStartsAtTheLatestDemotion()
    {
        var row = new WolfgateMentor { GrantedAt = Now.AddDays(-60) };
        MentorRows.AddHistory(row, Now.AddDays(-60), null, "granted trainee");
        MentorRows.AddHistory(row, Now.AddDays(-40), null, MentorRows.HistoryPromoted);
        MentorRows.AddHistory(row, Now.AddDays(-10), null, "tier trainee");
        MentorRows.AddHistory(row, Now.AddDays(-5), null, "tier trainee");

        var noHistory = new WolfgateMentor { GrantedAt = Now.AddDays(-3) };
        Assert.Multiple(() =>
        {
            Assert.That(MentorRows.TraineeSince(row), Is.EqualTo(Now.AddDays(-10)), "A second change to the same tier doesn't restart it.");
            Assert.That(MentorRows.TraineeSince(noHistory), Is.EqualTo(Now.AddDays(-3)));
        });
    }

    [Test]
    public void SuspensionHistory()
    {
        var row = new WolfgateMentor();
        MentorRows.AddHistory(row, Now.AddDays(-3), null, "granted mentor");
        MentorRows.AddHistory(row, Now.AddDays(-2), null, MentorRows.HistorySuspendedMentorBan, "Testing");
        Assert.That(MentorRows.SuspendedByBan(row));

        MentorRows.AddHistory(row, Now.AddDays(-1), null, MentorRows.StateResigned);
        Assert.That(MentorRows.ResignedWhileSuspended(row));

        MentorRows.AddHistory(row, Now, null, "granted trainee");
        MentorRows.AddHistory(row, Now, null, MentorRows.StateResigned);
        Assert.That(MentorRows.ResignedWhileSuspended(row), Is.False, "Their last resignation was while active.");
    }

    [Test]
    public void Promotion()
    {
        var days = TimeSpan.FromDays(14);
        Assert.Multiple(() =>
        {
            Assert.That(MentorEligibility.Promotable(10, 5, 4, days, 10, 0.8f, 14), "Ten resolved, 80 % helpful, two weeks.");
            Assert.That(MentorEligibility.Promotable(9, 5, 5, days, 10, 0.8f, 14), Is.False, "Too few resolved.");
            Assert.That(MentorEligibility.Promotable(10, 5, 3, days, 10, 0.8f, 14), Is.False, "Rated too low.");
            Assert.That(MentorEligibility.Promotable(10, 5, 5, days - TimeSpan.FromHours(1), 10, 0.8f, 14), Is.False,
                "Not long enough on the roster.");
            Assert.That(MentorEligibility.Promotable(10, 0, 0, days, 10, 0.8f, 14), "No ratings to fall short of.");
        });
    }
}
