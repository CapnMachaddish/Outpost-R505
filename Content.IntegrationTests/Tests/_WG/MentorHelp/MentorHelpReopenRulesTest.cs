#nullable enable
using Content.Server._WG.MentorHelp;
using Content.Shared._WG.MentorHelp;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>
/// A claimer reopens only a question they marked answered, and once; a reopened question can be rated again; nobody
/// hands a question to the one who already holds it.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMentorHelpSystem))]
public sealed class MentorHelpReopenRulesTest
{
    [Test]
    public async Task ClaimerReopensOnceAndRatingCanChange()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var help = server.System<WGMentorHelpSystem>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var (mentor, other) = await MentorHelpTicketTest.TwoMentors(pair);
        var player = await MentorHelpTicketTest.FreshDummy(pair, "player");

        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);

            Assert.That(help.Open(player, "How do I pay my crew?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            var ticket = help.GetOpenTicket(player.UserId)!;
            Assert.That(help.Claim(mentor, ticket.Id));
            Assert.That(help.Transfer(mentor, ticket.Id, mentor.Name), Is.False, "Not to themselves.");
            Assert.That(help.PostAsResponder(mentor, ticket.Id, "From the bank terminal."));

            // The asker ends it: the claimer can't bring it back.
            Assert.That(help.End(player));
            Assert.That(help.ReopenAsResponder(mentor, ticket.Id), Is.False, "Not after the asker ended it.");
            Assert.That(help.ResponderView(ticket, mentor).ReopenUntil, Is.Null);

            // The asker rates it, then reopens it and can rate again.
            Assert.That(help.Rate(player, false, null));
            Assert.That(help.Rate(player, true, null), Is.False, "Once a closing.");
            Assert.That(help.Reopen(player));
            Assert.That(help.Resolve(mentor, ticket.Id));
            Assert.That(help.PlayerView(ticket).Rated, Is.False, "A reopened question can be rated again.");
            Assert.That(help.Rate(player, true, "Better now."));
            Assert.That(ticket.Rating, Is.EqualTo(1));

            // Marked answered: the claimer reopens it once, not twice.
            Assert.That(help.ReopenAsResponder(mentor, ticket.Id));
            Assert.That(help.Resolve(mentor, ticket.Id));
            Assert.That(help.ReopenAsResponder(mentor, ticket.Id), Is.False, "One reopen for the claimer.");
            Assert.That(help.ReopenAsResponder(other, ticket.Id), Is.False, "Nor for a mentor who didn't hold it.");

            help.End(player);
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 30);
        });

        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}
