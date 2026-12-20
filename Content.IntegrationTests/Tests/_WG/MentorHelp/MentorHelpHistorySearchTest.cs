#nullable enable
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.MentorHelp;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared._WG.MentorHelp;
using Content.Shared.Administration;
using Robust.Shared.Localization;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>
/// The History tab's search: a word in a message finds its ticket, a Mentor gets only the tickets they took part in,
/// and a search shorter than three letters isn't looked for in the messages.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMentorHelpHistorySystem))]
public sealed class MentorHelpHistorySearchTest
{
    [Test]
    public async Task SearchFindsTextAndKeepsMentorsToTheirTickets()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var history = server.System<WGMentorHelpHistorySystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var admins = server.ResolveDependency<IAdminManager>();
        var loc = server.ResolveDependency<ILocalizationManager>();

        var (first, second) = await MentorHelpTicketTest.TwoMentors(pair);
        var staff = await MentorHelpTicketTest.FreshDummy(pair, "staff");
        await server.WaitPost(() => admins.PromoteHost(staff));
        await MentorHelpTicketTest.WaitFor(pair, () => admins.HasAdminFlag(staff, AdminFlags.Adminhelp),
            "The staff dummy never became staff.");

        // A word no other ticket has. Its first two letters are in no ticket's name or number here.
        var word = $"qj{Guid.NewGuid():N}"[..12];
        var opened = DateTime.UtcNow.AddMinutes(-10);
        var firsts = await AddTicket(pair, db, "Ada Vance", first, $"How do I find the {word} console?", opened, false);
        var seconds = await AddTicket(pair, db, "Bo Rinn", second, $"Is the {word} console on every ship?", opened, false);
        var secret = await AddTicket(pair, db, "Cass Dune", first, "Can my changeling buy a ship?", opened, true);

        var staffWord = await Ids(pair, history, staff, word);
        var firstWord = await Ids(pair, history, first, word);
        var secondWord = await Ids(pair, history, second, word);
        var firstAll = await Search(pair, history, first, "");
        var firstByName = await Ids(pair, history, first, "cass dune");
        var staffByMentor = await Ids(pair, history, staff, first.Name);
        var staffShort = await Ids(pair, history, staff, word[..2]);
        var staffThree = await Ids(pair, history, staff, word[..3]);

        Assert.Multiple(() =>
        {
            Assert.That(staffWord, Has.Member(firsts).And.Member(seconds), "Staff find both by a word in a message.");
            Assert.That(firstWord, Has.Member(firsts), "A Mentor finds their own ticket by a word in it.");
            Assert.That(firstWord, Has.No.Member(seconds), "A Mentor doesn't get a ticket they had no part in.");
            Assert.That(secondWord, Has.Member(seconds).And.No.Member(firsts));
            Assert.That(firstAll.Rows.Select(r => r.Id), Has.Member(firsts).And.Member(secret).And.No.Member(seconds));
            Assert.That(firstAll.Rows.Single(r => r.Id == secret).Asker, Is.EqualTo(loc.GetString("wg-mhelp-asker-secret")),
                "A Mentor isn't told who asked a spoiler-safe question.");
            Assert.That(firstAll.Rows.Single(r => r.Id == firsts).AskerUsername, Is.Null, "Mentors never get usernames.");
            Assert.That(firstByName, Has.No.Member(secret), "Nor can they find it by the asker's name.");
            Assert.That(staffByMentor, Has.Member(firsts).And.No.Member(seconds), "Staff find a Mentor's tickets by username.");
            Assert.That(staffShort, Has.No.Member(firsts).And.No.Member(seconds), "Two letters aren't searched for in the messages.");
            Assert.That(staffThree, Has.Member(firsts).And.Member(seconds), "Three letters are.");
        });

        var own = await MentorHelpTicketTest.Run(pair, () => history.TranscriptAsync(first, firsts));
        var other = await MentorHelpTicketTest.Run(pair, () => history.TranscriptAsync(first, seconds));
        Assert.That(own, Is.Not.Null);
        var lines = own!;
        Assert.Multiple(() =>
        {
            Assert.That(lines.Select(l => l.Text), Has.Some.Contains(word));
            Assert.That(lines.First(l => l.Role == MentorSenderRole.Player).Sender, Is.EqualTo("Ada Vance"), "The asker by character name.");
            Assert.That(lines.First(l => l.Role == MentorSenderRole.Mentor).Own, "The reader's own reply is marked theirs.");
            Assert.That(other, Is.Null, "A Mentor can't read a ticket they had no part in.");
        });

        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }

    /// <summary>A closed ticket the mentor answered: the asker's question, then the mentor's reply.</summary>
    private static async Task<int> AddTicket(
        TestPair pair,
        IServerDbManager db,
        string character,
        ICommonSession mentor,
        string question,
        DateTime opened,
        bool secret)
    {
        var asker = Guid.NewGuid();
        var id = await MentorHelpTicketTest.Run(pair, () => db.AddMentorTicketAsync(new WolfgateMentorTicket
        {
            PlayerUserId = asker,
            CharacterName = character,
            SecretRole = secret,
            OpenedAt = opened,
            ClaimedBy = mentor.UserId.UserId,
            ClosedAt = opened.AddMinutes(5),
            CloseReason = "resolved",
        }));

        await MentorHelpTicketTest.Run(pair, () => db.AddMentorTicketMessageAsync(new WolfgateMentorTicketMessage
        {
            TicketId = id,
            SenderUserId = asker,
            SenderRole = "player",
            Text = question,
            SentAt = opened,
        }));
        await MentorHelpTicketTest.Run(pair, () => db.AddMentorTicketMessageAsync(new WolfgateMentorTicketMessage
        {
            TicketId = id,
            SenderUserId = mentor.UserId.UserId,
            SenderRole = "mentor",
            Text = "Ask at the shipyard.",
            SentAt = opened.AddMinutes(1),
        }));
        return id;
    }

    private static Task<MentorHelpHistoryPage> Search(TestPair pair, WGMentorHelpHistorySystem history, ICommonSession viewer, string search)
    {
        return MentorHelpTicketTest.Run(pair, () => history.SearchAsync(viewer, search, 0));
    }

    private static async Task<int[]> Ids(TestPair pair, WGMentorHelpHistorySystem history, ICommonSession viewer, string search)
    {
        return (await Search(pair, history, viewer, search)).Rows.Select(r => r.Id).ToArray();
    }
}
