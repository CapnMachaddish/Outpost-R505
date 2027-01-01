#nullable enable
using System.Linq;
using Content.Server._WG.MentorHelp;
using Content.Server.Administration.Managers;
using Content.Shared._WG.MentorHelp;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>What a client sends is checked on the server: a player who isn't a mentor or staff can't act on tickets, and requests are rate limited.</summary>
[TestFixture]
[TestOf(typeof(WGMentorHelpSystem))]
public sealed class MentorHelpRequestTest
{
    [Test]
    public async Task RequestsAreCheckedAndLimited()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var help = server.System<WGMentorHelpSystem>();
        var canned = server.System<WGMentorHelpCannedSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();

        // The connected client plays a player: not staff, not a mentor.
        var client = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        await server.WaitPost(() =>
        {
            if (admins.IsAdmin(client, includeDeAdmin: true))
                admins.DeAdmin(client);

            cfg.SetCVar(MentorHelpCVars.RateLimitPeriod, 600f);
            cfg.SetCVar(MentorHelpCVars.RateLimitCount, 1000);
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);
        });

        var asker = await MentorHelpTicketTest.FreshDummy(pair, "asker");
        MentorTicket ticket = null!;
        var cannedCount = 0;
        await server.WaitPost(() =>
        {
            Assert.That(help.IsResponder(client), Is.False);
            Assert.That(help.Open(asker, "How do I fly?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            ticket = help.GetOpenTicket(asker.UserId)!;
            cannedCount = canned.Answers.Count;
        });

        void Send(EntityEventArgs ev) => pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(ev);

        await pair.Client.WaitPost(() =>
        {
            Send(new WGMentorHelpActionRequest { TicketId = ticket.Id, Action = MentorHelpAction.Claim });
            Send(new WGMentorHelpPostRequest { TicketId = ticket.Id, Text = "Let me answer that." });
            Send(new WGMentorHelpTypingRequest { TicketId = ticket.Id, Typing = true });
            Send(new WGMentorHelpActionRequest { TicketId = ticket.Id, Action = MentorHelpAction.Escalate });
            Send(new WGMentorHelpActionRequest { TicketId = ticket.Id, Action = MentorHelpAction.Resolve });
            Send(new WGMentorHelpFromAHelpRequest { Player = asker.UserId });
            Send(new WGMentorCannedSaveRequest { Answer = new MentorCannedAnswer { Title = "Spam", Text = "Spam" } });
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(ticket.Claimer, Is.Null, "A player can't claim.");
                Assert.That(ticket.Lines, Has.Count.EqualTo(1), "A player can't answer someone else's question.");
                Assert.That(ticket.Typing, Is.Empty, "A player's typing mark doesn't reach a ticket they can't see.");
                Assert.That(ticket.Closed, Is.False, "A player can't resolve or escalate.");
                Assert.That(canned.Answers, Has.Count.EqualTo(cannedCount), "A player can't add canned answers.");
            });
        });

        // The player's own question opens; with the limit used up, what follows is dropped.
        await pair.Client.WaitPost(() => Send(new WGMentorHelpOpenRequest { Text = "My own question" }));
        await MentorHelpTicketTest.WaitFor(pair, () => help.GetOpenTicket(client.UserId) != null, "The player's question never opened.");

        await server.WaitPost(() => cfg.SetCVar(MentorHelpCVars.RateLimitCount, 0));
        await pair.Client.WaitPost(() =>
        {
            for (var i = 0; i < 5; i++)
            {
                Send(new WGMentorHelpPostRequest { Text = $"More {i}" });
            }
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(help.GetOpenTicket(client.UserId)!.Lines, Has.Count.EqualTo(1), "Posts over the rate limit are dropped.");

            help.End(client);
            help.End(asker);
            cfg.SetCVar(MentorHelpCVars.RateLimitCount, MentorHelpCVars.RateLimitCount.DefaultValue);
            cfg.SetCVar(MentorHelpCVars.RateLimitPeriod, MentorHelpCVars.RateLimitPeriod.DefaultValue);
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 30);
        });

        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}
