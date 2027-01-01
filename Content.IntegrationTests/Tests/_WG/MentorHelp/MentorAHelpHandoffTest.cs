#nullable enable
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.AHelpTickets;
using Content.Server._WG.MentorHelp;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared._WG.AHelpTickets;
using Content.Shared._WG.EventStaff;
using Content.Shared._WG.MentorHelp;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using ClientBwoinkSystem = Content.Client.Administration.Systems.BwoinkSystem;
using ServerBwoinkSystem = Content.Server.Administration.Systems.BwoinkSystem;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>Staff move an ahelp to Mentor Help, mentors send a ticket to staff, and the asker can report it.</summary>
[TestFixture]
[TestOf(typeof(WGMentorHelpSystem))]
public sealed class MentorAHelpHandoffTest
{
    [Test]
    public async Task SendEscalateReport()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var help = server.System<WGMentorHelpSystem>();
        var bwoink = server.System<ServerBwoinkSystem>();
        var tickets = server.System<AHelpTicketSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var db = server.ResolveDependency<IServerDbManager>();

        var player = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var (mentor, _) = await MentorHelpTicketTest.TwoMentors(pair);
        var staff = await MentorHelpTicketTest.FreshDummy(pair, "staff");
        await server.WaitPost(() => admins.PromoteHost(staff));
        await MentorHelpTicketTest.WaitFor(pair, () => admins.HasAdminFlag(staff, AdminFlags.Adminhelp), "Staff never got Adminhelp.");

        // The player asks a how-to question in the ahelp.
        await pair.Client.WaitPost(() =>
            pair.Client.System<ClientBwoinkSystem>().Send(player.UserId, "How do I fly a shuttle?", true, false));
        await MentorHelpTicketTest.WaitFor(pair, () => bwoink.LastPlayerAHelpText(player.UserId) == "How do I fly a shuttle?",
            "The ahelp line never reached the server.");

        // Staff send it to Mentor Help: a ticket opens with that text.
        AHelpTicketInfo escalated = null!;
        var escalatedId = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(help.OpenFromAHelp(mentor, player.UserId), Is.False, "A mentor isn't staff.");
            Assert.That(help.OpenFromAHelp(staff, player.UserId));

            var ticket = help.GetOpenTicket(player.UserId)!;
            Assert.Multiple(() =>
            {
                Assert.That(ticket.FromAhelp);
                Assert.That(ticket.Lines.Single().Text, Is.EqualTo("How do I fly a shuttle?"));
                Assert.That(bwoink.IsAHelpClaimed(player.UserId), Is.False);
            });

            // A mentor sends it on to staff: closed, and a gameplay ahelp ticket opens with the conversation.
            Assert.That(help.Claim(mentor, ticket.Id));
            Assert.That(help.PostAsResponder(mentor, ticket.Id, "This one needs staff."));
            Assert.That(tickets.GetOpenTicket(player.UserId), Is.Null, "The ahelp was resolved when it moved.");
            Assert.That(help.Escalate(mentor, ticket.Id));
            escalated = tickets.GetOpenTicket(player.UserId)!;
            escalatedId = ticket.Id;
            Assert.That(escalated, Is.Not.Null, "Sending to staff opens an ahelp ticket.");
            Assert.Multiple(() =>
            {
                Assert.That(ticket.CloseReason, Is.EqualTo(MentorCloseReason.Escalated));
                Assert.That(escalated.Category, Is.EqualTo(AHelpCategory.Gameplay));
                Assert.That(escalated.State, Is.EqualTo(AHelpTicketState.Open));
                Assert.That(bwoink.GetAHelpCategory(player.UserId), Is.EqualTo(AHelpCategory.Gameplay));
                Assert.That(help.Escalate(mentor, ticket.Id), Is.False, "Already closed.");
            });

            // Staff take it; a report while it is open joins it and leaves its category and claim alone.
            tickets.StaffAction(staff, escalated.Key, AHelpTicketAction.Claim);
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);
            Assert.That(help.Open(player, "Another question", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            var second = help.GetOpenTicket(player.UserId)!;
            Assert.That(help.Report(player), Is.False, "Nothing to report before a mentor answered.");
            Assert.That(help.PostAsResponder(mentor, second.Id, "An answer."));
            Assert.That(help.Report(player));
            Assert.That(help.Report(player), Is.False, "Once a ticket.");
            Assert.Multiple(() =>
            {
                Assert.That(second.Reported);
                Assert.That(help.PlayerView(second).Reported);
                Assert.That(tickets.GetOpenTicket(player.UserId)?.Key, Is.EqualTo(escalated.Key));
                Assert.That(escalated.State, Is.EqualTo(AHelpTicketState.Claimed));
                Assert.That(escalated.AssigneeName, Is.EqualTo(staff.Name));
                Assert.That(bwoink.IsAHelpClaimed(player.UserId));
                Assert.That(bwoink.GetAHelpCategory(player.UserId), Is.EqualTo(AHelpCategory.Gameplay));
            });
            help.End(player);

            // With no ahelp open, a report opens one as a player issue.
            tickets.StaffAction(staff, escalated.Key, AHelpTicketAction.Resolve);
            Assert.That(help.Open(player, "A third question", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            var third = help.GetOpenTicket(player.UserId)!;
            Assert.That(help.PostAsResponder(mentor, third.Id, "Another answer."));
            Assert.That(help.Report(player));
            var reported = tickets.GetOpenTicket(player.UserId)!;
            Assert.That(reported, Is.Not.Null, "A report opens an ahelp ticket.");
            Assert.Multiple(() =>
            {
                Assert.That(reported.Key, Is.Not.EqualTo(escalated.Key));
                Assert.That(reported.Category, Is.EqualTo(AHelpCategory.Player));
                Assert.That(reported.State, Is.EqualTo(AHelpTicketState.Open));
                Assert.That(bwoink.GetAHelpCategory(player.UserId), Is.EqualTo(AHelpCategory.Player));
            });

            help.End(player);
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 30);
        });

        // The escalation is stored as a line of its ahelp ticket, tagged with the Mentor Help ticket.
        await MentorHelpTicketTest.Run(pair, async () =>
        {
            await tickets.FlushAsync();
            return true;
        });
        Assert.That(escalated.Number, Is.GreaterThan(0), "The ahelp ticket should have been stored.");
        var (_, lines) = await MentorHelpTicketTest.Run(pair, () => db.GetAhelpTicketTranscriptAsync(escalated.Number));
        Assert.That(lines.Any(l => l.Source == "system" && l.Text.Contains($"#{escalatedId}") && l.Text.Contains("This one needs staff.")),
            "The ahelp ticket should hold the Mentor Help conversation, tagged with its number.");

        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }

    /// <summary>A question Mentor Help forwarded to staff can't be sent straight back; a new ahelp line can.</summary>
    [Test]
    public async Task FallbackQuestionIsNotSentBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var help = server.System<WGMentorHelpSystem>();
        var bwoink = server.System<ServerBwoinkSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();

        var player = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var staff = await MentorHelpTicketTest.FreshDummy(pair, "staff");
        await server.WaitPost(() => admins.PromoteHost(staff));
        await MentorHelpTicketTest.WaitFor(pair, () => admins.HasAdminFlag(staff, AdminFlags.Adminhelp), "Staff never got Adminhelp.");

        MentorTicket ticket = null!;
        await server.WaitPost(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);
            cfg.SetCVar(MentorHelpCVars.FallbackMinutes, 0.01f);
            Assert.That(help.Open(player, "Nobody answers this", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            ticket = help.GetOpenTicket(player.UserId)!;
        });

        await MentorHelpTicketTest.WaitFor(pair, () => ticket.Closed, "The ticket never fell back.");
        await server.WaitAssertion(() =>
        {
            Assert.That(ticket.CloseReason, Is.EqualTo(MentorCloseReason.Fallback));
            Assert.That(bwoink.LastPlayerAHelpText(player.UserId), Is.Null, "The forwarded question isn't the player's own line.");
            Assert.That(help.OpenFromAHelp(staff, player.UserId), Is.False, "It can't be sent back to Mentor Help.");
            cfg.SetCVar(MentorHelpCVars.FallbackMinutes, 5f);
        });

        // A line the player writes themselves can still be handed over.
        await pair.Client.WaitPost(() =>
            pair.Client.System<ClientBwoinkSystem>().Send(player.UserId, "Actually, how do I dock?", true, false));
        await MentorHelpTicketTest.WaitFor(pair, () => bwoink.LastPlayerAHelpText(player.UserId) == "Actually, how do I dock?",
            "The new ahelp line never reached the server.");

        await server.WaitAssertion(() =>
        {
            Assert.That(help.OpenFromAHelp(staff, player.UserId));
            help.End(player);
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 30);
        });

        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}
