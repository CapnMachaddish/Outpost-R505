#nullable enable
using System.Linq;
using Content.Client._WG.MentorHelp;
using Content.IntegrationTests.Pair;
using Content.Server._WG.MentorHelp;
using Content.Server._WG.Mentors;
using Content.Server.Administration.Managers;
using Content.Shared._WG.MentorHelp;
using Content.Shared._WG.Mentors;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>
/// The round's tickets outlast the reopen window: an asker who reconnects gets their questions back, and a mentor who
/// loses and regains Mentor status, or reconnects, gets back the closed tickets they answered.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMentorHelpSystem))]
public sealed class MentorHelpHistoryTest
{
    [Test]
    public async Task AskerGetsTheRoundsQuestionsBackAfterReconnecting()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var help = server.System<WGMentorHelpSystem>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var players = server.ResolveDependency<IPlayerManager>();

        var asker = players.Sessions.Single();
        var name = asker.Name;
        var (mentor, _) = await MentorHelpTicketTest.TwoMentors(pair);

        MentorTicket first = null!;
        MentorTicket second = null!;
        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);
            Assert.That(help.Open(asker, "How do I dock?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            first = help.GetOpenTicket(asker.UserId)!;
            Assert.That(help.PostAsResponder(mentor, first.Id, "Use the shuttle console."));
            Assert.That(help.Resolve(mentor, first.Id));

            // As if it closed longer than the reopen window ago.
            first.ClosedTime -= WGMentorHelpSystem.ReopenWindow;
        });

        await MentorHelpTicketTest.WaitFor(pair, () => first.Archived, "The closed question was never archived.");
        await server.WaitAssertion(() =>
        {
            Assert.That(help.Tickets.ContainsKey(first.Id), "An archived question is kept for the round.");
            Assert.That(help.GetCurrentTicket(asker.UserId), Is.Null, "The window goes back to the question form.");

            Assert.That(help.Open(asker, "And how do I undock?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            second = help.GetOpenTicket(asker.UserId)!;
            Assert.That(help.End(asker));
        });

        await Reconnect(pair, name);
        await WaitClient(pair, c => c.Own?.Id == second.Id && c.History.Any(t => t.Id == first.Id),
            "The asker's questions never came back after reconnecting.");

        await pair.Client.WaitAssertion(() =>
        {
            var client = pair.Client.System<WGClientMentorHelpSystem>();
            var earlier = client.History.Single(t => t.Id == first.Id);
            Assert.Multiple(() =>
            {
                Assert.That(client.Own!.Status, Is.EqualTo(MentorTicketStatus.Closed));
                Assert.That(client.Own.Lines.Select(l => l.Text), Is.EqualTo(new[] { "And how do I undock?" }));
                Assert.That(earlier.CloseReason, Is.EqualTo(MentorCloseReason.Resolved));
                Assert.That(earlier.Lines.Select(l => l.Text), Is.EqualTo(new[] { "How do I dock?", "Use the shuttle console." }));
            });
        });

        await server.WaitPost(() => cfg.SetCVar(MentorHelpCVars.TicketCooldown, 30));
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MentorGetsTheRoundsTicketsBackAfterRevokeAndGrant()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var help = server.System<WGMentorHelpSystem>();
        var mentors = server.System<WGMentorSystem>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var players = server.ResolveDependency<IPlayerManager>();
        var admins = server.ResolveDependency<IAdminManager>();

        // The connected client is the mentor; it must not be staff, who keep every closed ticket.
        var mentor = players.Sessions.Single();
        var name = mentor.Name;
        await server.WaitPost(() =>
        {
            if (admins.IsAdmin(mentor, includeDeAdmin: true))
                admins.DeAdmin(mentor);
        });
        await Grant(pair, mentors, mentor.UserId);

        var asker = await MentorHelpTicketTest.FreshDummy(pair, "asker");
        MentorTicket helped = null!;
        MentorTicket passedBy = null!;
        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);
            Assert.That(mentors.IsOnDuty(mentor.UserId));

            Assert.That(help.Open(asker, "How do I fly?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            helped = help.GetOpenTicket(asker.UserId)!;
            Assert.That(help.PostAsResponder(mentor, helped.Id, "Press the thrusters."));
            Assert.That(help.Resolve(mentor, helped.Id));

            // One the mentor had no part in.
            Assert.That(help.Open(asker, "Where is the bar?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            passedBy = help.GetOpenTicket(asker.UserId)!;
            Assert.That(help.End(asker));

            helped.ClosedTime -= WGMentorHelpSystem.ReopenWindow;
            passedBy.ClosedTime -= WGMentorHelpSystem.ReopenWindow;
        });

        await MentorHelpTicketTest.WaitFor(pair, () => helped.Archived && passedBy.Archived, "The closed tickets were never archived.");
        await WaitClient(pair, c => c.Tickets.ContainsKey(helped.Id) && !c.Tickets.ContainsKey(passedBy.Id),
            "An archived ticket should stay with the mentor who answered it and leave the others.");

        // Revoked: the queue goes.
        await MentorHelpTicketTest.Run(pair, () => mentors.RevokeAsync(mentor.UserId, null, "Testing"));
        await WaitClient(pair, c => !c.Responder && c.Tickets.Count == 0, "The revoked mentor kept the queue.");

        // Granted again: the ticket they answered comes back with its conversation.
        await Grant(pair, mentors, mentor.UserId);
        await WaitClient(pair, c => c.Tickets.TryGetValue(helped.Id, out var t) && t.Lines.Count == 2,
            "The answered ticket never came back after Mentor was granted again.");
        await AssertHelped();

        // So does a reconnect.
        await Reconnect(pair, name);
        await MentorHelpTicketTest.WaitFor(pair, () => mentors.IsOnDuty(mentor.UserId), "The mentor never came back on duty.");
        await WaitClient(pair, c => c.Tickets.TryGetValue(helped.Id, out var t) && t.Lines.Count == 2,
            "The answered ticket never came back after reconnecting.");
        await AssertHelped();

        await server.WaitPost(() => cfg.SetCVar(MentorHelpCVars.TicketCooldown, 30));
        await MentorHelpTicketTest.Run(pair, () => mentors.RevokeAsync(mentor.UserId, null, "Testing"));
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
        return;

        async Task AssertHelped()
        {
            await pair.Client.WaitAssertion(() =>
            {
                var client = pair.Client.System<WGClientMentorHelpSystem>();
                var ticket = client.Tickets[helped.Id];
                Assert.Multiple(() =>
                {
                    Assert.That(client.Tickets.ContainsKey(passedBy.Id), Is.False);
                    Assert.That(ticket.Status, Is.EqualTo(MentorTicketStatus.Closed));
                    Assert.That(ticket.Lines.Select(l => l.Text), Is.EqualTo(new[] { "How do I fly?", "Press the thrusters." }));
                });
            });
        }
    }

    private static async Task Grant(TestPair pair, WGMentorSystem mentors, NetUserId user)
    {
        await MentorHelpTicketTest.Run(pair, async () =>
        {
            await mentors.GrantAsync(user, MentorTier.Mentor, null, MentorRows.SourceStaff);
            return true;
        });
    }

    private static async Task Reconnect(TestPair pair, string name)
    {
        var clientNet = pair.Client.ResolveDependency<IClientNetManager>();
        await pair.Client.WaitPost(() => clientNet.ClientDisconnect("For testing"));
        await pair.RunTicksSync(10);
        await pair.Client.WaitPost(() => clientNet.ClientConnect(null!, 0, name));

        var players = pair.Server.ResolveDependency<IPlayerManager>();
        await MentorHelpTicketTest.WaitFor(pair,
            () => players.TryGetSessionByUsername(name, out var session) && session.Status == SessionStatus.InGame,
            "The client never came back.");
        await pair.RunTicksSync(10);
    }

    /// <summary>Polls the client's Mentor Help state on the client's own thread.</summary>
    private static async Task WaitClient(TestPair pair, Func<WGClientMentorHelpSystem, bool> done, string message)
    {
        var met = false;
        for (var i = 0; i < 300 && !met; i++)
        {
            await pair.RunTicksSync(1);
            await pair.Client.WaitPost(() => met = done(pair.Client.System<WGClientMentorHelpSystem>()));
        }

        Assert.That(met, message);
    }
}
