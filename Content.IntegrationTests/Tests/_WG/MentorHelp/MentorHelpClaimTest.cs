#nullable enable
using System.Linq;
using Content.Server._WG.MentorHelp;
using Content.Server._WG.Mentors;
using Content.Shared._WG.MentorHelp;
using Content.Shared._WG.Mentors;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>A claim nobody acts on goes back to the queue: a claimer who stays silent, enters the round, goes off duty or is switched off.</summary>
[TestFixture]
[TestOf(typeof(WGMentorHelpSystem))]
public sealed class MentorHelpClaimTest
{
    [Test]
    public async Task StaleClaimsAreReleased()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var help = server.System<WGMentorHelpSystem>();
        var mentors = server.System<WGMentorSystem>();
        var cfg = server.ResolveDependency<IConfigurationManager>();

        var player = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var (mentor, _) = await MentorHelpTicketTest.TwoMentors(pair);

        // Claimed and never answered: the claim lapses and the question waits in the queue again.
        MentorTicket ticket = null!;
        await server.WaitPost(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);
            cfg.SetCVar(MentorHelpCVars.ClaimMinutes, 0.01f);
            Assert.That(help.Open(player, "Anyone there?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            ticket = help.GetOpenTicket(player.UserId)!;
            Assert.That(help.Claim(mentor, ticket.Id));
        });

        await MentorHelpTicketTest.WaitFor(pair, () => ticket.Claimer == null, "The silent claim never lapsed.");
        Assert.Multiple(() =>
        {
            Assert.That(ticket.Status, Is.EqualTo(MentorTicketStatus.Waiting));
            Assert.That(ticket.Closed, Is.False, "It went back to the queue, not to staff.");
        });

        // Answered, resolved, then the mentor goes off duty: the player's reopen doesn't go back to them.
        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(MentorHelpCVars.ClaimMinutes, 10f);
            Assert.That(help.PostAsResponder(mentor, ticket.Id, "Here."));
            Assert.That(ticket.Claimer, Is.EqualTo(mentor.UserId));
            Assert.That(help.Resolve(mentor, ticket.Id));
            Assert.That(mentors.SetDuty(mentor, false));
            Assert.That(help.Reopen(player));
            Assert.Multiple(() =>
            {
                Assert.That(ticket.Claimer, Is.Null, "An off-duty claimer can't answer the reopened question.");
                Assert.That(ticket.Status, Is.EqualTo(MentorTicketStatus.Waiting));
            });

            Assert.That(mentors.SetDuty(mentor, true));
            help.End(player);
        });

        // Only staff close a question nobody answered.
        await server.WaitAssertion(() =>
        {
            Assert.That(help.Open(player, "Unanswered", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            var unanswered = help.GetOpenTicket(player.UserId)!;
            Assert.That(help.Resolve(mentor, unanswered.Id), Is.False, "A mentor can't resolve an unanswered question.");
            help.End(player);
        });

        // Mentors switched off: the claim goes and no question opens.
        await server.WaitPost(() =>
        {
            Assert.That(help.Open(player, "Last one", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            ticket = help.GetOpenTicket(player.UserId)!;
            Assert.That(help.Claim(mentor, ticket.Id));
            cfg.SetCVar(MentorCVars.Enabled, false);
        });

        await MentorHelpTicketTest.WaitFor(pair, () => ticket.Claimer == null, "Switching mentors off kept the claim.");
        await server.WaitAssertion(() =>
        {
            help.End(player);
            Assert.That(help.Open(player, "Off?", null, false), Is.EqualTo(MentorHelpOpenResult.Disabled));
            cfg.SetCVar(MentorCVars.Enabled, true);
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 30);
        });

        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }

    /// <summary>A mentor out of the round holds a spoiler-safe question, then joins the round: the claim goes back.</summary>
    [Test]
    public async Task SecretClaimEndsInTheRound()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var help = server.System<WGMentorHelpSystem>();
        var players = server.ResolveDependency<IPlayerManager>();
        var entities = server.ResolveDependency<IEntityManager>();

        var player = players.Sessions.Single();
        var (mentor, _) = await MentorHelpTicketTest.TwoMentors(pair);

        MentorTicket ticket = null!;
        await server.WaitAssertion(() =>
        {
            Assert.That(help.Open(player, "About my secret role", null, true), Is.EqualTo(MentorHelpOpenResult.Opened));
            ticket = help.GetOpenTicket(player.UserId)!;
            Assert.That(help.Claim(mentor, ticket.Id));

            entities.System<SharedMapSystem>().CreateMap(out var mapId);
            var body = entities.Spawn("CrateGenericSteel", new MapCoordinates(0, 0, mapId));
            players.SetAttachedEntity(mentor, body);
        });

        await MentorHelpTicketTest.WaitFor(pair, () => ticket.Claimer == null, "The claim stayed with a mentor in the round.");
        await server.WaitAssertion(() =>
        {
            Assert.That(help.CanSee(mentor, ticket), Is.False);
            players.SetAttachedEntity(mentor, null);
            help.End(player);
        });

        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}
