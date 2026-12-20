#nullable enable
using Content.IntegrationTests.Tests._WG.MentorHelp;
using Content.Server._WG.Mentors;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared._WG.Mentors;
using Content.Shared.Administration;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._WG.Mentors;

/// <summary>
/// Staff Testing on the Mentoring page: a Moderator joins at a tier and leaves with no reapply wait, free to apply at
/// once, and may apply past the requirements; a player without the flag gets nothing.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMentorApplicationSystem))]
public sealed class MentorStaffBypassTest
{
    [Test]
    public async Task JoinLeaveAndApply()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var admins = server.ResolveDependency<IAdminManager>();
        var applications = server.System<WGMentorApplicationSystem>();
        var mentors = server.System<WGMentorSystem>();

        var staff = await MentorHelpTicketTest.FreshDummy(pair, "tester");
        var player = await MentorHelpTicketTest.FreshDummy(pair, "player");
        await server.WaitPost(() => admins.PromoteHost(staff));
        await MentorHelpTicketTest.WaitFor(pair, () => admins.HasAdminFlag(staff, AdminFlags.Moderator),
            "Staff never got Moderator.");

        // Staff read applications without being mentors; a player doesn't.
        var review = server.System<WGMentorStaffSystem>();
        await server.WaitAssertion(() =>
        {
            Assert.That(mentors.IsMentor(staff.UserId), Is.False);
            Assert.That(review.CanSeeApplications(staff));
            Assert.That(review.CanSeeApplications(player), Is.False);
        });

        // Join at Senior: on the roster at once, with none of the hours.
        Assert.That(await MentorHelpTicketTest.Run(pair, () =>
            applications.StaffTestAsync(staff, MentorPageAction.StaffJoin, MentorTier.Senior)), Is.Null);
        await MentorHelpTicketTest.WaitFor(pair, () => mentors.GetTier(staff.UserId) == MentorTier.Senior,
            "Staff never joined at Senior.");

        var row = await MentorHelpTicketTest.Run(pair, () => db.GetMentorAsync(staff.UserId.UserId));
        Assert.Multiple(() =>
        {
            Assert.That(row, Is.Not.Null);
            Assert.That(MentorRows.OnRoster(row!));
            Assert.That(MentorRows.TierFromDb(row!.Tier), Is.EqualTo(MentorTier.Senior));
            Assert.That(row!.Source, Is.EqualTo(MentorRows.SourceStaffTest));
        });

        var page = await MentorHelpTicketTest.Run(pair, () => applications.BuildPageAsync(staff.UserId, staff));
        Assert.That(page.StaffBypass, "A Moderator sees Staff Testing.");

        // Leave: off the roster with no row, so no resignation and no wait.
        Assert.That(await MentorHelpTicketTest.Run(pair, () =>
            applications.StaffTestAsync(staff, MentorPageAction.StaffLeave, MentorTier.Trainee)), Is.Null);
        await MentorHelpTicketTest.WaitFor(pair, () => !mentors.IsMentor(staff.UserId), "Staff never left the roster.");
        Assert.That(await MentorHelpTicketTest.Run(pair, () => db.GetMentorAsync(staff.UserId.UserId)), Is.Null);

        await server.WaitPost(() => cfg.SetCVar(MentorCVars.MinHours, 0f));
        page = await MentorHelpTicketTest.Run(pair, () => applications.BuildPageAsync(staff.UserId, null));
        Assert.Multiple(() =>
        {
            Assert.That(page.Status, Is.EqualTo(MentorPageStatus.Apply));
            Assert.That(page.ReapplyAfter, Is.Null);
            Assert.That(page.Blocks, Does.Not.Contain(MentorBlock.Reapply));
            Assert.That(page.DenialReason, Is.Null);
        });

        // They can apply straight away.
        Assert.That(await MentorHelpTicketTest.Run(pair, () =>
            applications.ApplyCoreAsync(staff.UserId, null, MentorApplicationTest.Answers, true)), Is.Null);

        // Without Moderator, StaffJoin does nothing.
        Assert.That(admins.HasAdminFlag(player, AdminFlags.Moderator), Is.False);
        await MentorHelpTicketTest.Run(pair, () =>
            applications.StaffTestAsync(player, MentorPageAction.StaffJoin, MentorTier.Senior));
        await pair.RunTicksSync(5);
        var playerPage = await MentorHelpTicketTest.Run(pair, () => applications.BuildPageAsync(player.UserId, player));
        var playerRow = await MentorHelpTicketTest.Run(pair, () => db.GetMentorAsync(player.UserId.UserId));
        Assert.Multiple(() =>
        {
            Assert.That(mentors.IsMentor(player.UserId), Is.False);
            Assert.That(playerRow, Is.Null);
            Assert.That(playerPage.StaffBypass, Is.False);
        });

        await server.WaitPost(() => cfg.SetCVar(MentorCVars.MinHours, MentorCVars.MinHours.DefaultValue));
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A Moderator with none of the hours applies anyway and the application waits for review like a player's; a
    /// player with none of the hours is still refused.
    /// </summary>
    [Test]
    public async Task ApplyPastTheRequirements()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var admins = server.ResolveDependency<IAdminManager>();
        var applications = server.System<WGMentorApplicationSystem>();
        var mentors = server.System<WGMentorSystem>();

        await server.WaitPost(() => cfg.SetCVar(MentorCVars.ApplicationMode, "review"));
        var staff = await MentorHelpTicketTest.FreshDummy(pair, "tester");
        var player = await MentorHelpTicketTest.FreshDummy(pair, "player");
        await server.WaitPost(() => admins.PromoteHost(staff));
        await MentorHelpTicketTest.WaitFor(pair, () => admins.HasAdminFlag(staff, AdminFlags.Moderator),
            "Staff never got Moderator.");

        // The page shows the missing hours to staff too, along with the bypass.
        var page = await MentorHelpTicketTest.Run(pair, () => applications.BuildPageAsync(staff.UserId, staff));
        Assert.Multiple(() =>
        {
            Assert.That(page.Status, Is.EqualTo(MentorPageStatus.Apply));
            Assert.That(page.Blocks, Does.Contain(MentorBlock.Hours));
            Assert.That(page.StaffBypass);
        });

        // Review mode: the Moderator's application waits in the queue.
        Assert.That(await MentorHelpTicketTest.Run(pair, () =>
            applications.ApplyCoreAsync(staff.UserId, staff, MentorApplicationTest.Answers, true)), Is.Null);
        var stored = await MentorHelpTicketTest.Run(pair, () => db.GetMentorApplicationsAsync(null, staff.UserId.UserId));
        Assert.Multiple(() =>
        {
            Assert.That(stored, Has.Count.EqualTo(1));
            Assert.That(stored[0].State, Is.EqualTo(WGMentorApplicationSystem.StatePending));
            Assert.That(WGMentorApplicationSystem.StaffTested(stored[0]));
            Assert.That(mentors.IsMentor(staff.UserId), Is.False);
        });

        page = await MentorHelpTicketTest.Run(pair, () => applications.BuildPageAsync(staff.UserId, staff));
        Assert.That(page.Status, Is.EqualTo(MentorPageStatus.Pending));
        Assert.That(await MentorHelpTicketTest.Run(pair, () =>
            applications.ApplyCoreAsync(staff.UserId, staff, MentorApplicationTest.Answers, true)),
            Is.Not.Null, "One pending application at a time, for staff too.");

        // Without Moderator, the hours still stop them.
        Assert.That(admins.HasAdminFlag(player, AdminFlags.Moderator), Is.False);
        Assert.That(await MentorHelpTicketTest.Run(pair, () =>
            applications.ApplyCoreAsync(player.UserId, player, MentorApplicationTest.Answers, true)), Is.Not.Null);
        Assert.That(await MentorHelpTicketTest.Run(pair, () => db.GetMentorApplicationsAsync(null, player.UserId.UserId)),
            Is.Empty);

        // Approving it isn't stopped by the hours it went in without.
        Assert.That(await MentorHelpTicketTest.Run(pair, () =>
            applications.ReviewAsync(stored[0].Id, true, "", 0, null, true)), Is.Null);
        await MentorHelpTicketTest.WaitFor(pair, () => mentors.GetTier(staff.UserId) == MentorTier.Trainee,
            "The approved Staff tester never became a Trainee.");

        await server.WaitPost(() => cfg.SetCVar(MentorCVars.ApplicationMode, MentorCVars.ApplicationMode.DefaultValue));
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}
