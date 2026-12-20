#nullable enable
using System.Linq;
using Content.Server._WG.MentorHelp;
using Content.Server.Administration.Managers;
using Content.Shared._WG.MentorHelp;
using Content.Shared.Administration;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>
/// A mentor's own question is listed for them but stays theirs to ask, not answer; the claimer and staff reopen
/// closed tickets; staff act on tickets another mentor holds.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMentorHelpSystem))]
public sealed class MentorHelpStaffControlTest
{
    [Test]
    public async Task OwnQuestionReopenAndStaffOverride()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var help = server.System<WGMentorHelpSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();

        // A fresh dummy: the pair's own client connected locally, so it is a host admin.
        var (asker, answerer) = await MentorHelpTicketTest.TwoMentors(pair);
        var player = await MentorHelpTicketTest.FreshDummy(pair, "player");
        var staff = await MentorHelpTicketTest.FreshDummy(pair, "staff");
        await server.WaitPost(() => admins.PromoteHost(staff));
        await MentorHelpTicketTest.WaitFor(pair, () => admins.HasAdminFlag(staff, AdminFlags.Adminhelp), "Staff never got Adminhelp.");

        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);

            // An on-duty mentor asks: it is listed for them, named as an asker sees it, and they can't answer it.
            Assert.That(help.Open(asker, "How do refits work?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            var own = help.GetOpenTicket(asker.UserId)!;
            Assert.Multiple(() =>
            {
                Assert.That(help.CanSee(asker, own), Is.False, "Nobody answers their own question.");
                Assert.That(help.CanList(asker, own), "A responder's own question is in their queue.");
                Assert.That(help.CanList(player, own), Is.False, "A player's queue is empty.");
                Assert.That(help.Claim(asker, own.Id), Is.False);
                Assert.That(help.Resolve(asker, own.Id), Is.False);
            });

            Assert.That(help.Claim(answerer, own.Id));
            Assert.That(help.PostAsResponder(answerer, own.Id, "Use a refit console."));
            var mine = help.ResponderView(own, asker);
            Assert.Multiple(() =>
            {
                Assert.That(mine.Mine);
                Assert.That(mine.Lines.Select(l => l.Sender), Has.None.EqualTo(answerer.Name), "The asker sees only \"Mentor\".");
                Assert.That(mine.ClaimedBy, Is.Not.EqualTo(answerer.Name));
                Assert.That(help.ResponderView(own, answerer).Mine, Is.False);

                // The claimer may hand it to staff, not back to the asker or to themselves.
                var handTo = help.ResponderView(own, answerer).HandTo;
                Assert.That(handTo, Does.Contain(staff.Name));
                Assert.That(handTo, Does.Not.Contain(asker.Name));
                Assert.That(handTo, Does.Not.Contain(answerer.Name));
                Assert.That(mine.HandTo, Is.Empty, "The asker hands nothing on.");
            });

            // The claimer resolves, then reopens it; the asker can't reopen it as a responder.
            Assert.That(help.Resolve(answerer, own.Id));
            Assert.That(help.ResponderView(own, answerer).ReopenUntil, Is.Not.Null);
            Assert.That(help.ReopenAsResponder(asker, own.Id), Is.False);
            Assert.That(help.ReopenAsResponder(answerer, own.Id));
            Assert.That(own.Status, Is.EqualTo(MentorTicketStatus.Claimed));
            Assert.That(help.End(asker));

            // A player's ticket held by a mentor: staff unclaim it, and reopen it after it went to staff.
            Assert.That(help.Open(player, "Where is the cargo shuttle?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            var ticket = help.GetOpenTicket(player.UserId)!;
            Assert.That(help.Claim(answerer, ticket.Id));
            Assert.That(help.Unclaim(staff, ticket.Id), "Staff may unclaim another's ticket.");
            Assert.That(help.Claim(answerer, ticket.Id));
            Assert.That(help.Escalate(answerer, ticket.Id));
            Assert.That(help.ResponderView(ticket, answerer).ReopenUntil, Is.Null, "A mentor can't reopen a ticket sent to staff.");
            Assert.That(help.ReopenAsResponder(answerer, ticket.Id), Is.False);
            Assert.That(help.ReopenAsResponder(staff, ticket.Id), "Staff may.");
            Assert.That(ticket.Closed, Is.False);

            // A reply from the asker reopens a question marked answered.
            Assert.That(help.Resolve(staff, ticket.Id));
            Assert.That(help.PostAsPlayer(player, "Wait, where is it on the map?"));
            Assert.That(ticket.Closed, Is.False, "The reply reopened it.");
            Assert.That(ticket.Lines.Last().Text, Is.EqualTo("Wait, where is it on the map?"));

            // Asking again drops the closed question, so there is nothing left to reopen.
            Assert.That(help.Resolve(staff, ticket.Id));
            Assert.That(help.Open(player, "One more", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            Assert.That(help.ReopenAsResponder(staff, ticket.Id), Is.False);
            help.End(player);

            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 30);
        });

        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}
