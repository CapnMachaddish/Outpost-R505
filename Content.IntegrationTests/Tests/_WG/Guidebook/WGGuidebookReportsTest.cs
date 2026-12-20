#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Guidebook;
using Content.Server._WG.Guidebook.Signals;
using Content.Server.Database;
using Content.Shared._WG.Feedback;
using Content.Shared._WG.Guidebook;
using Content.Shared._WG.Guidebook.Signals;
using Content.Shared.Guidebook;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using WGGuideReportClientSystem = Content.Client._WG.Guidebook.Signals.WGGuideReportClientSystem;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>
/// The guidebook's own report queue: a report is checked and stored, listed and decided with a reply, the reply reaches
/// the player and is marked seen, and the daily limit holds. Bug reports in the Feedback module know nothing of it.
/// </summary>
[TestFixture]
[TestOf(typeof(WGGuideReportSystem))]
public sealed class WGGuidebookReportsTest
{
    private const string Hash = "0123456789abcdef";

    [Test]
    public void FeedbackHasNoGuidebookCategory()
    {
        Assert.That(FeedbackRules.Categories, Does.Not.Contain("guidebook"));
    }

    [Test]
    public void ReportTextIsChecked()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideReportRules.CleanText("  The third step is wrong.  "), Is.EqualTo("The third step is wrong."));
            Assert.That(WGGuideReportRules.CleanText("bad"), Is.Null, "Too short.");
            Assert.That(WGGuideReportRules.CleanText(new string('x', WGGuideReportRules.MaxTextLength + 1)), Is.Null, "Too long.");
            Assert.That(WGGuideReportRules.CleanText("Line one\nline\u0007 two"), Is.EqualTo("Line one\nline two"));
            Assert.That(WGGuideReportRules.CleanText(null), Is.Null);

            Assert.That(WGGuideReportRules.ValidHeading("power-basics-2"), Is.True);
            Assert.That(WGGuideReportRules.ValidHeading("Power Basics"), Is.False);
            Assert.That(WGGuideReportRules.ValidHeading(null), Is.False);
        });
    }

    [Test]
    public async Task ReportRoundTripsAndTheReplyReachesThePlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var db = server.ResolveDependency<IServerDbManager>();
        var reports = server.System<WGGuideReportSystem>();
        var clientReports = client.System<WGGuideReportClientSystem>();
        var user = server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId;
        var page = await CountablePage(pair);

        var filed = await Await(pair, () => reports.FileAsync(user, page, Hash, "first-step", "The first step names the wrong tool."));
        Assert.Multiple(() =>
        {
            Assert.That(filed.Error, Is.Null);
            Assert.That(filed.Id, Is.GreaterThan(0));
        });

        var open = await Await(pair, () => db.GetGuidebookReportsAsync(WGGuideReportStatus.Open, page, null, 50));
        var listed = open.SingleOrDefault(r => r.Id == filed.Id);
        Assert.That(listed, Is.Not.Null, "The report is listed as open on its page.");
        Assert.Multiple(() =>
        {
            Assert.That(listed!.Player, Is.EqualTo(user.UserId));
            Assert.That(listed.Heading, Is.EqualTo("first-step"));
            Assert.That(listed.PageHash, Is.EqualTo(Hash));
            Assert.That(listed.Text, Is.EqualTo("The first step names the wrong tool."));
            Assert.That(listed.HandledAt, Is.Null);
        });

        var counts = await Await(pair, () => db.GetGuidebookOpenReportCountsAsync(page));
        Assert.That(counts.GetValueOrDefault(page), Is.GreaterThanOrEqualTo(1));

        Assert.Multiple(async () =>
        {
            Assert.That(await Await(pair, () => reports.DecideAsync(filed.Id, "maybe", "x", null, "Mod")), Is.False,
                "An unknown status is refused.");
            Assert.That(await Await(pair, () => reports.DecideAsync(int.MaxValue, WGGuideReportStatus.Resolved, null, null, "Mod")),
                Is.False, "An unknown report is refused.");
        });

        Assert.That(await Await(pair, () => reports.DecideAsync(filed.Id, WGGuideReportStatus.Resolved, "  Fixed in the next update.  ",
            null, "Mod")));

        var decided = await Await(pair, () => db.GetGuidebookReportAsync(filed.Id));
        Assert.Multiple(() =>
        {
            Assert.That(decided!.Status, Is.EqualTo(WGGuideReportStatus.Resolved));
            Assert.That(decided.Reply, Is.EqualTo("Fixed in the next update."));
            Assert.That(decided.HandledByName, Is.EqualTo("Mod"));
            Assert.That(decided.HandledAt, Is.Not.Null);
            Assert.That(decided.ReplySeen, Is.False);
        });

        // The client asks for its replies, as it does when the guidebook opens; dismissing them marks them seen.
        List<WGGuideReportReply>? received = null;
        Action<List<WGGuideReportReply>> onReplies = replies => received = replies;
        await client.WaitPost(() =>
        {
            clientReports.RepliesReceived += onReplies;
            client.EntMan.EntityNetManager.SendSystemNetworkMessage(new WGGuideReportRepliesRequestEvent());
        });

        for (var i = 0; i < 300 && received == null; i++)
        {
            await pair.RunTicksSync(1);
        }

        await client.WaitPost(() => clientReports.RepliesReceived -= onReplies);
        Assert.That(received, Is.Not.Null, "The client never got its replies.");
        var reply = received!.SingleOrDefault(r => r.Id == filed.Id);
        Assert.That(reply, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(reply!.Page, Is.EqualTo(page));
            Assert.That(reply.Status, Is.EqualTo(WGGuideReportStatus.Resolved));
            Assert.That(reply.Reply, Is.EqualTo("Fixed in the next update."));
        });

        await client.WaitPost(() => clientReports.MarkSeen(new List<int> { filed.Id }));
        var seen = false;
        for (var i = 0; i < 50 && !seen; i++)
        {
            await pair.RunTicksSync(5);
            seen = (await Await(pair, () => db.GetGuidebookReportAsync(filed.Id)))!.ReplySeen;
        }

        Assert.That(seen, "The dismissed reply was never marked seen.");
        var unseen = await Await(pair, () => reports.UnseenRepliesAsync(user));
        Assert.That(unseen.Select(r => r.Id), Does.Not.Contain(filed.Id));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReportsOverTheDailyLimitAreRefused()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var reports = server.System<WGGuideReportSystem>();
        var user = new NetUserId(Guid.NewGuid());
        var page = await CountablePage(pair);

        await server.WaitPost(() => server.CfgMan.SetCVar(WGGuidebookServerCVars.ReportsPerDay, 2));

        var first = await Await(pair, () => reports.FileAsync(user, page, Hash, null, "First report on this page."));
        var second = await Await(pair, () => reports.FileAsync(user, page, Hash, "Not A Slug", "Second report on this page."));
        var third = await Await(pair, () => reports.FileAsync(user, page, Hash, null, "Third report on this page."));
        var unknown = await Await(pair, () => reports.FileAsync(new NetUserId(Guid.NewGuid()), "WGNoSuchPage", Hash, null,
            "A report on no page."));
        var shortText = await Await(pair, () => reports.FileAsync(new NetUserId(Guid.NewGuid()), page, Hash, null, "bad"));
        var badHash = await Await(pair, () => reports.FileAsync(new NetUserId(Guid.NewGuid()), page, "nothex", null,
            "A report with a bad hash."));

        await server.WaitPost(() => server.CfgMan.SetCVar(WGGuidebookServerCVars.ReportsPerDay, 3));

        Assert.Multiple(() =>
        {
            Assert.That(first.Error, Is.Null);
            Assert.That(second.Error, Is.Null);
            Assert.That(third.Error, Is.EqualTo("wg-guidebook-report-error-limit"));
            Assert.That(third.Id, Is.Zero);
            Assert.That(unknown.Error, Is.EqualTo("wg-guidebook-report-error-invalid"));
            Assert.That(shortText.Error, Is.EqualTo("wg-guidebook-report-error-length"));
            Assert.That(badHash.Error, Is.EqualTo("wg-guidebook-report-error-invalid"));
        });

        var db = server.ResolveDependency<IServerDbManager>();
        var stored = await Await(pair, () => db.GetGuidebookReportAsync(second.Id));
        Assert.That(stored!.Heading, Is.Null, "A section that isn't a slug is dropped.");

        await pair.CleanReturnAsync();
    }

    private static async Task<string> CountablePage(TestPair pair)
    {
        var proto = pair.Server.ResolveDependency<IPrototypeManager>();
        var signals = pair.Server.System<WGGuideSignalsSystem>();
        string page = default!;
        await pair.Server.WaitPost(() =>
        {
            page = proto.EnumeratePrototypes<GuideEntryPrototype>()
                .Select(e => e.ID)
                .OrderBy(id => id, StringComparer.Ordinal)
                .First(signals.Countable);
        });

        return page;
    }

    private static async Task<T> Await<T>(TestPair pair, Func<Task<T>> start)
    {
        Task<T> task = default!;
        await pair.Server.WaitPost(() => task = start());
        for (var i = 0; i < 600 && !task.IsCompleted; i++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(task.IsCompleted, "The database call never finished.");
        return await task;
    }
}
