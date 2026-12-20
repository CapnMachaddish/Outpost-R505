#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.MentorHelp;
using Content.Server._WG.Mentors;
using Content.Server.Database;
using Content.Shared._WG.Mentors;
using Content.Shared.Database;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Mentors;

/// <summary>
/// Applications under load and against real records: one application per double submit, one decision per two
/// reviews, stale and own applications, approvals, withdrawing, and the record check reading bans and notes.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMentorApplicationSystem))]
public sealed class MentorReviewTest
{
    [Test]
    public async Task ApplyingAndReviewingOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var applications = server.System<WGMentorApplicationSystem>();
        var mentors = server.System<WGMentorSystem>();
        var answers = MentorApplicationTest.Answers;

        await server.WaitPost(() =>
        {
            cfg.SetCVar(MentorCVars.MinHours, 0f);
            cfg.SetCVar(MentorCVars.ApplicationMode, "review");
        });

        // A double submit: both calls finish, one application goes in.
        var twice = await MentorHelpTicketTest.FreshDummy(pair, "twice");
        var results = await MentorHelpTicketTest.Run(pair, () => Task.WhenAll(
            applications.ApplyCoreAsync(twice.UserId, null, answers, true),
            applications.ApplyCoreAsync(twice.UserId, null, answers, true)));
        var pending = await Pending(pair, db, twice.UserId);
        Assert.Multiple(() =>
        {
            Assert.That(results.Count(r => r == null), Is.EqualTo(1), "One of the two went in.");
            Assert.That(pending, Has.Count.EqualTo(1), "One application stored.");
        });

        // No answers: refused.
        var blank = await MentorHelpTicketTest.FreshDummy(pair, "blank");
        Assert.That(await MentorHelpTicketTest.Run(pair, () =>
                applications.ApplyCoreAsync(blank.UserId, null, new Dictionary<string, string>(), true)),
            Is.Not.Null, "The required answers are missing.");

        // The applicant can't decide their own application.
        var id = pending.Single().Id;
        Assert.That(await MentorHelpTicketTest.Run(pair, () => applications.ReviewAsync(id, true, "", 0, twice.UserId, true)),
            Is.Not.Null);

        // Two reviews at once: one decides, the other finds it gone, and the roster agrees with the stored decision.
        var reviews = await MentorHelpTicketTest.Run(pair, () => Task.WhenAll(
            applications.ReviewAsync(id, true, "", 0, null, true),
            applications.ReviewAsync(id, false, "No.", 0, null, true)));
        Assert.That(reviews.Count(r => r == null), Is.EqualTo(1), "Exactly one review went through.");

        var decided = await MentorHelpTicketTest.Run(pair, () => db.GetMentorApplicationAsync(id));
        await MentorHelpTicketTest.WaitFor(pair,
            () => mentors.IsMentor(twice.UserId) == (decided!.State == WGMentorApplicationSystem.StateApproved),
            "The roster doesn't match the decision.");

        // A stale application: staff grant the applicant Senior, which closes it, and a later approval can't demote them.
        var stale = await MentorHelpTicketTest.FreshDummy(pair, "stale");
        Assert.That(await MentorHelpTicketTest.Run(pair, () => applications.ApplyCoreAsync(stale.UserId, null, answers, true)), Is.Null);
        var staleId = (await Pending(pair, db, stale.UserId)).Single().Id;
        Assert.That(await MentorHelpTicketTest.Run(pair, () => mentors.GrantAsync(stale.UserId, MentorTier.Senior, null, MentorRows.SourceStaff)));
        var leftOver = await Pending(pair, db, stale.UserId);
        var lateReview = await MentorHelpTicketTest.Run(pair, () => applications.ReviewAsync(staleId, true, "", 0, null, true));
        Assert.Multiple(() =>
        {
            Assert.That(leftOver, Is.Empty, "The grant closed the application.");
            Assert.That(lateReview, Is.Not.Null);
            Assert.That(mentors.GetTier(stale.UserId), Is.EqualTo(MentorTier.Senior));
        });

        // A plain approval makes a Trainee; a Senior Mentor can't approve over a concern only staff may see.
        var approved = await MentorHelpTicketTest.FreshDummy(pair, "approved");
        Assert.That(await MentorHelpTicketTest.Run(pair, () => applications.ApplyCoreAsync(approved.UserId, null, answers, true)), Is.Null);
        var approvedId = (await Pending(pair, db, approved.UserId)).Single().Id;
        Assert.That(await MentorHelpTicketTest.Run(pair, () => applications.ReviewAsync(approvedId, true, "", 0, stale.UserId, false)), Is.Null);
        await MentorHelpTicketTest.WaitFor(pair, () => mentors.GetTier(approved.UserId) == MentorTier.Trainee, "Approval didn't grant.");

        // Withdrawing takes it out of the queue and frees them to apply again.
        var withdrawn = await MentorHelpTicketTest.FreshDummy(pair, "withdrawn");
        Assert.That(await MentorHelpTicketTest.Run(pair, () => applications.ApplyCoreAsync(withdrawn.UserId, null, answers, true)), Is.Null);
        Assert.That(await MentorHelpTicketTest.Run(pair, () => applications.WithdrawAsync(withdrawn.UserId)));
        Assert.That(await Pending(pair, db, withdrawn.UserId), Is.Empty);
        Assert.That(await MentorHelpTicketTest.Run(pair, () => applications.ApplyCoreAsync(withdrawn.UserId, null, answers, true)), Is.Null);

        // A mode the server doesn't know is hybrid: a spotless record goes through at once.
        await server.WaitPost(() => cfg.SetCVar(MentorCVars.ApplicationMode, "hybird"));
        var typo = await MentorHelpTicketTest.FreshDummy(pair, "typo");
        Assert.That(await MentorHelpTicketTest.Run(pair, () => applications.ApplyCoreAsync(typo.UserId, null, answers, true)), Is.Null);
        await MentorHelpTicketTest.WaitFor(pair, () => mentors.IsMentor(typo.UserId), "An unknown mode wasn't treated as hybrid.");

        await server.WaitPost(() =>
        {
            cfg.SetCVar(MentorCVars.ApplicationMode, MentorCVars.ApplicationMode.DefaultValue);
            cfg.SetCVar(MentorCVars.MinHours, MentorCVars.MinHours.DefaultValue);
        });
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RecordReadsBansAndNotes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var applications = server.System<WGMentorApplicationSystem>();
        var staff = server.System<WGMentorStaffSystem>();
        var now = DateTimeOffset.UtcNow;

        // A secret note never blocks, so the player learns nothing of it; it sends the application to staff.
        var noted = await MentorHelpTicketTest.FreshDummy(pair, "noted");
        await MentorHelpTicketTest.Run(pair, async () =>
        {
            await db.UpdatePlayerRecordAsync(noted.UserId, noted.Name, IPAddress.Loopback, null);
            return await db.AddAdminNote(null, noted.UserId.UserId, TimeSpan.Zero, "Testing", NoteSeverity.High, true,
                noted.UserId.UserId, now, null);
        });

        var record = await MentorHelpTicketTest.Run(pair, () => applications.GatherAsync(noted.UserId, null, null));
        var result = MentorEligibility.Check(record, 0, DateTime.UtcNow);
        Assert.Multiple(() =>
        {
            Assert.That(result.Blocks, Does.Not.Contain(MentorBlock.Record));
            Assert.That(result.Concerns.Select(c => c.Kind), Does.Contain(MentorConcern.SecretNotes));
            Assert.That(result.Spotless, Is.False);
        });

        // Queued in hybrid mode. A Senior Mentor sees only that it needs staff; staff without View Notes see that
        // notes exist; staff with it see the concern.
        await server.WaitPost(() => cfg.SetCVar(MentorCVars.MinHours, 0f));
        Assert.That(await MentorHelpTicketTest.Run(pair, () =>
            applications.ApplyCoreAsync(noted.UserId, null, MentorApplicationTest.Answers, true)), Is.Null);

        MentorApplicationRow Row(List<MentorApplicationRow> rows) => rows.Single(r => r.User == noted.UserId);
        var senior = Row(await MentorHelpTicketTest.Run(pair, () => staff.ApplicationsAsync(false, false)));
        var noNotes = Row(await MentorHelpTicketTest.Run(pair, () => staff.ApplicationsAsync(true, false)));
        var withNotes = Row(await MentorHelpTicketTest.Run(pair, () => staff.ApplicationsAsync(true, true)));
        Assert.Multiple(() =>
        {
            Assert.That(senior.Concerns, Is.Empty);
            Assert.That(senior.NeedsStaff);
            Assert.That(noNotes.Concerns, Is.Empty);
            Assert.That(noNotes.NotesHidden);
            Assert.That(withNotes.Concerns.Select(c => c.Kind), Does.Contain(MentorConcern.SecretNotes));
        });

        Assert.That(await MentorHelpTicketTest.Run(pair, () =>
                applications.ReviewAsync(senior.Id, true, "", 0, null, false)),
            Is.Not.Null, "Only staff approve over a concern.");
        await server.WaitPost(() => cfg.SetCVar(MentorCVars.MinHours, MentorCVars.MinHours.DefaultValue));

        // Bans: one placed long ago that ended inside the window counts; a pardoned one is a concern; an old one is gone.
        var banned = await MentorHelpTicketTest.FreshDummy(pair, "banned");
        await MentorHelpTicketTest.Run(pair, async () =>
        {
            await AddRoleBan(db, banned.UserId, now.AddDays(-100), now.AddDays(-5), null);
            await AddRoleBan(db, banned.UserId, now.AddDays(-20), now.AddDays(-10), now.AddDays(-15));
            await AddRoleBan(db, banned.UserId, now.AddDays(-300), now.AddDays(-200), null);
            return true;
        });

        record = await MentorHelpTicketTest.Run(pair, () => applications.GatherAsync(banned.UserId, null, null));
        result = MentorEligibility.Check(record, 0, DateTime.UtcNow);
        Assert.Multiple(() =>
        {
            Assert.That(record.RecentBans, Is.EqualTo(1));
            Assert.That(record.PardonedBans, Is.EqualTo(1));
            Assert.That(record.ActiveBan, Is.False, "Every ban is over.");
            Assert.That(result.Blocks, Does.Contain(MentorBlock.Record));
        });

        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }

    private static async Task<List<WolfgateMentorApplication>> Pending(TestPair pair, IServerDbManager db, NetUserId user)
    {
        return await MentorHelpTicketTest.Run(pair, () =>
            db.GetMentorApplicationsAsync(WGMentorApplicationSystem.StatePending, user.UserId));
    }

    /// <summary>A Mentor Help mute placed and ended at the given times, pardoned when given.</summary>
    private static async Task AddRoleBan(IServerDbManager db, NetUserId user, DateTimeOffset placed, DateTimeOffset ends,
        DateTimeOffset? pardoned)
    {
        var ban = await db.AddServerRoleBanAsync(new ServerRoleBanDef(null, user, null, null, placed, ends, null,
            TimeSpan.Zero, "Testing", NoteSeverity.None, null, null, MentorBans.HelpRole));

        if (pardoned is { } at && ban.Id is { } id)
            await db.AddServerRoleUnbanAsync(new ServerRoleUnbanDef(id, null, at));
    }
}
