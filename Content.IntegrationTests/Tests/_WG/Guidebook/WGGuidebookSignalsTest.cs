#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Guidebook.UI;
using Content.Server._WG.Guidebook;
using Content.Server._WG.Guidebook.Signals;
using Content.Server.Database;
using Content.Shared._WG.Guidebook;
using Content.Shared._WG.Guidebook.Signals;
using Content.Shared.Guidebook;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using WGGuideDwellClock = Content.Client._WG.Guidebook.Signals.WGGuideDwellClock;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>
/// Reading signals: views are timed and checked, search terms cleaned, readers counted once a day across writes, votes
/// checked, and what the server adds up reaches the database.
/// </summary>
[TestFixture]
public sealed class WGGuidebookSignalsTest
{
    private static readonly DateTime Day = new(2001, 2, 3, 0, 0, 0, DateTimeKind.Utc);

    private static TimeSpan At(double seconds)
    {
        return TimeSpan.FromSeconds(seconds);
    }

    [Test]
    public void DwellClockTimesViews()
    {
        var clock = new WGGuideDwellClock();

        Assert.That(clock.Show("A", At(0)), Is.Null, "Nothing was being timed.");
        Assert.That(clock.Show("A", At(5)), Is.Null, "A jump within the page carries on the view.");

        var a = clock.Show("B", At(30));
        Assert.That(a, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(a!.Page, Is.EqualTo("A"));
            Assert.That(a.Seconds, Is.EqualTo(30));
        });

        Assert.That(clock.Show("C", At(31.5)), Is.Null, "A view under two seconds is dropped.");

        var c = clock.Stop(At(31.5 + 3600));
        Assert.That(c?.Seconds, Is.EqualTo(WGGuideSignalRules.MaxViewSeconds), "A view is capped at ten minutes.");
        Assert.Multiple(() =>
        {
            Assert.That(clock.Page, Is.Null);
            Assert.That(clock.Stop(At(4000)), Is.Null, "Stopping twice ends nothing.");
        });

        // Closed and reopened: the time it was closed doesn't count.
        clock.Show("D", At(5000));
        Assert.That(clock.Stop(At(5010))?.Seconds, Is.EqualTo(10));
        clock.Show("D", At(9000));
        Assert.That(clock.Stop(At(9004))?.Seconds, Is.EqualTo(4));
    }

    [Test]
    public void ViewsAndTermsAreChecked()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideSignalRules.ViewSeconds(1.9), Is.Null);
            Assert.That(WGGuideSignalRules.ViewSeconds(2), Is.EqualTo(2));
            Assert.That(WGGuideSignalRules.ViewSeconds(601), Is.EqualTo(600));
            Assert.That(WGGuideSignalRules.ViewSeconds(double.NaN), Is.Null);
            Assert.That(WGGuideSignalRules.ValidViewSeconds(1), Is.False);
            Assert.That(WGGuideSignalRules.ValidViewSeconds(600), Is.True);
            Assert.That(WGGuideSignalRules.ValidViewSeconds(601), Is.False);

            Assert.That(WGGuideSignalRules.ValidPageId("Engineering_2-a"), Is.True);
            Assert.That(WGGuideSignalRules.ValidPageId(""), Is.False);
            Assert.That(WGGuideSignalRules.ValidPageId("Bad Page"), Is.False);
            Assert.That(WGGuideSignalRules.ValidPageId(new string('a', 129)), Is.False);

            Assert.That(WGGuideSignalRules.NormalizeTerm("  Fuel   Cell  "), Is.EqualTo("fuel cell"));
            Assert.That(WGGuideSignalRules.NormalizeTerm("ab"), Is.Null, "Too short.");
            Assert.That(WGGuideSignalRules.NormalizeTerm(" a b "), Is.EqualTo("a b"));
            Assert.That(WGGuideSignalRules.NormalizeTerm(new string('x', 64)), Has.Length.EqualTo(64));
            Assert.That(WGGuideSignalRules.NormalizeTerm(new string('x', 65)), Is.Null, "Too long.");
            Assert.That(WGGuideSignalRules.NormalizeTerm("bad\u0007term"), Is.Null, "Control characters are refused.");
            Assert.That(WGGuideSignalRules.NormalizeTerm(null), Is.Null);
        });
    }

    [Test]
    public void VotesAreChecked()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideSignalRules.ValidHash("0123456789abcdef"), Is.True);
            Assert.That(WGGuideSignalRules.ValidHash("0123456789ABCDEF"), Is.False, "Page data writes lowercase.");
            Assert.That(WGGuideSignalRules.ValidHash("0123456789abcde"), Is.False);
            Assert.That(WGGuideSignalRules.ValidHash("0123456789abcdeg"), Is.False);
            Assert.That(WGGuideSignalRules.ValidHash(null), Is.False);

            Assert.That(WGGuideSignalRules.ValidVote(true, null), Is.True);
            Assert.That(WGGuideSignalRules.ValidVote(true, "unclear"), Is.False, "A helpful vote has no reason.");
            Assert.That(WGGuideSignalRules.ValidVote(false, null), Is.False, "An unhelpful vote needs a reason.");
            Assert.That(WGGuideSignalRules.ValidVote(false, "bored"), Is.False);
            foreach (var reason in WGGuideSignalRules.Reasons)
            {
                Assert.That(WGGuideSignalRules.ValidVote(false, reason), Is.True, reason);
            }
        });
    }

    [Test]
    public void ReadersCountOnceAcrossWrites()
    {
        var tally = new WGGuidePageTally();
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();

        tally.Add(Day.AddHours(1), "A", alice, 10);
        tally.Add(Day.AddHours(2), "A", alice, 20);
        tally.Add(Day.AddHours(3), "A", bob, 5);

        var first = tally.Take(Day.AddHours(4)).Single();
        Assert.That(first.Day, Is.EqualTo(Day));
        Assert.That(first.Deltas, Is.EqualTo(new[] { new WGGuidePageStatDelta("A", 3, 2, 35) }));

        tally.Add(Day.AddHours(5), "A", alice, 7);
        tally.Add(Day.AddHours(6), "A", carol, 3);
        var second = tally.Take(Day.AddHours(7)).Single();
        Assert.That(second.Deltas, Is.EqualTo(new[] { new WGGuidePageStatDelta("A", 2, 1, 10) }),
            "Alice was counted by the first write; only Carol is new.");

        Assert.That(tally.Take(Day.AddHours(8)), Is.Empty, "Nothing new, nothing to write.");
        Assert.That(tally.Dirty, Is.False);

        // A failed write goes back and is sent again.
        tally.Add(Day.AddHours(9), "B", bob, 4);
        var failed = tally.Take(Day.AddHours(9)).Single();
        tally.Return(failed.Day, failed.Deltas);
        Assert.That(tally.Take(Day.AddHours(10)).Single().Deltas, Is.EqualTo(new[] { new WGGuidePageStatDelta("B", 1, 1, 4) }));

        // The next day starts its own count, and the old day is dropped once written.
        tally.Add(Day.AddDays(1), "A", alice, 9);
        var next = tally.Take(Day.AddDays(1)).Single();
        Assert.Multiple(() =>
        {
            Assert.That(next.Day, Is.EqualTo(Day.AddDays(1)));
            Assert.That(next.Deltas, Is.EqualTo(new[] { new WGGuidePageStatDelta("A", 1, 1, 9) }));
        });
    }

    [Test]
    public void WebLinksCarryPageAndSection()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuidebookWindow.WebLink("https://panel.example/guide/wolfgate", "Engineering", null),
                Is.EqualTo("https://panel.example/guide/wolfgate?page=Engineering"));
            Assert.That(WGGuidebookWindow.WebLink("https://panel.example/guide?x=1", "Engineering", "power-basics"),
                Is.EqualTo("https://panel.example/guide?x=1&page=Engineering#power-basics"));
        });
    }

    [Test]
    public async Task FlushedTotalsAndVotesReadBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var system = server.System<WGGuideSignalsSystem>();
        var alice = new NetUserId(Guid.NewGuid());
        var bob = new NetUserId(Guid.NewGuid());
        var term = "wgtest " + Guid.NewGuid().ToString("N")[..12];
        // The tally forgets a past day once it is written, so readers only count once within the current day.
        var today = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);

        string page = default!;
        await server.WaitPost(() =>
        {
            page = proto.EnumeratePrototypes<GuideEntryPrototype>()
                .Select(e => e.ID)
                .OrderBy(id => id, StringComparer.Ordinal)
                .First(system.Ratable);
        });

        var before = (await db.GetGuidebookPageStatsAsync(today, today, page)).SingleOrDefault();
        var missesBefore = (await db.GetGuidebookSearchMissesAsync(today, today, 1000)).SingleOrDefault(m => m.Term == term)?.Count ?? 0;

        Task flush = Task.CompletedTask;
        var counted = 0;
        await server.WaitPost(() =>
        {
            counted = system.RecordViews(alice, new List<WGGuideView>
            {
                new() { Page = page, Seconds = 30 },
                new() { Page = page, Seconds = 1 },
                new() { Page = "WGNoSuchPage", Seconds = 30 },
            }, today);
            system.RecordViews(bob, new List<WGGuideView> { new() { Page = page, Seconds = 15 } }, today);
            system.RecordMisses(alice, new List<string> { term, term.ToUpperInvariant(), "\u0001bad" }, today);
            flush = system.FlushAsync();
        });
        await flush;
        Assert.That(counted, Is.EqualTo(1), "A short view and an unknown page don't count.");

        await server.WaitPost(() =>
        {
            system.RecordViews(alice, new List<WGGuideView> { new() { Page = page, Seconds = 5 } }, today);
            flush = system.FlushAsync();
        });
        await flush;

        var after = (await db.GetGuidebookPageStatsAsync(today, today, page)).Single();
        var missesAfter = (await db.GetGuidebookSearchMissesAsync(today, today, 1000)).Single(m => m.Term == term).Count;
        Assert.Multiple(() =>
        {
            Assert.That(after.Views - (before?.Views ?? 0), Is.EqualTo(3));
            Assert.That(after.Seconds - (before?.Seconds ?? 0), Is.EqualTo(50));
            Assert.That(after.UniquePlayers - (before?.UniquePlayers ?? 0), Is.EqualTo(2), "Alice is counted once across both writes.");
            Assert.That(missesAfter - missesBefore, Is.EqualTo(1), "The same term twice from one player counts once.");
        });

        const string hash = "00000000000000cd";
        var vote = Task.FromResult<string?>(null);
        await server.WaitPost(() => vote = system.SetVoteAsync(alice, page, hash, false, null));
        var refused = await vote;
        await server.WaitPost(() => vote = system.SetVoteAsync(alice, page, hash, false, "unclear"));
        var stored = await vote;

        Assert.Multiple(() =>
        {
            Assert.That(refused, Is.Not.Null, "An unhelpful vote without a reason is refused.");
            Assert.That(stored, Is.Null);
        });

        var read = await db.GetGuidebookRatingAsync(alice.UserId, page);
        Assert.That(read, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(read!.PageHash, Is.EqualTo(hash));
            Assert.That(read.Helpful, Is.False);
            Assert.That(read.Reason, Is.EqualTo("unclear"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VisitsAreLoggedForThePlayerAndThePage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var system = server.System<WGGuideSignalsSystem>();
        var alice = new NetUserId(Guid.NewGuid());
        var bob = new NetUserId(Guid.NewGuid());
        var carol = new NetUserId(Guid.NewGuid());
        var now = DateTime.UtcNow;

        string page = default!;
        await server.WaitPost(() =>
        {
            page = proto.EnumeratePrototypes<GuideEntryPrototype>()
                .Select(e => e.ID)
                .OrderBy(id => id, StringComparer.Ordinal)
                .First(system.Countable);
        });

        var readersBefore = (await db.GetGuidebookReadersAsync(now.AddDays(-1), now, page)).SingleOrDefault()?.Readers ?? 0;

        Task flush = Task.CompletedTask;
        await server.WaitPost(() =>
        {
            system.RecordViews(alice, new List<WGGuideView> { new() { Page = page, Seconds = 40 } }, now);
            system.RecordViews(bob, new List<WGGuideView>
            {
                new() { Page = page, Seconds = 20 },
                new() { Page = page, Seconds = 12 },
            }, now);

            // With the log off, a view still counts towards the totals but leaves no visit.
            server.CfgMan.SetCVar(WGGuidebookServerCVars.VisitLog, false);
            system.RecordViews(carol, new List<WGGuideView> { new() { Page = page, Seconds = 30 } }, now);
            server.CfgMan.SetCVar(WGGuidebookServerCVars.VisitLog, true);

            Assert.That(system.QueuedVisits.Count(v => v.Player == bob.UserId), Is.EqualTo(2), "Visits wait for the next write.");
            flush = system.FlushAsync();
        });
        await flush;

        var alices = await db.GetGuidebookPlayerVisitsAsync(alice.UserId, null, 10);
        Assert.That(alices, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(alices[0].Page, Is.EqualTo(page));
            Assert.That(alices[0].Seconds, Is.EqualTo(40));
            Assert.That(alices[0].Opened, Is.EqualTo(now.AddSeconds(-40)).Within(TimeSpan.FromSeconds(1)),
                "A visit was opened its reading time before the view was reported.");
        });

        var bobs = await db.GetGuidebookPlayerVisitsAsync(bob.UserId, null, 10);
        Assert.That(bobs.Select(v => v.Seconds), Is.EqualTo(new[] { 12, 20 }), "Newest first.");
        var older = await db.GetGuidebookPlayerVisitsAsync(bob.UserId, bobs[0].Opened, 10);
        Assert.That(older.Select(v => v.Seconds), Is.EqualTo(new[] { 20 }), "before pages back through older visits.");
        Assert.That(await db.GetGuidebookPlayerVisitsAsync(carol.UserId, null, 10), Is.Empty);

        var visitors = await db.GetGuidebookPageVisitorsAsync(page, now.AddDays(-1), now, 5000);
        var aliceRow = visitors.SingleOrDefault(v => v.Player == alice.UserId);
        var bobRow = visitors.SingleOrDefault(v => v.Player == bob.UserId);
        Assert.Multiple(() =>
        {
            Assert.That(aliceRow?.Views, Is.EqualTo(1));
            Assert.That(aliceRow?.Seconds, Is.EqualTo(40));
            Assert.That(bobRow?.Views, Is.EqualTo(2));
            Assert.That(bobRow?.Seconds, Is.EqualTo(32));
            Assert.That(bobRow?.LastOpened, Is.EqualTo(now.AddSeconds(-12)).Within(TimeSpan.FromSeconds(1)));
            Assert.That(visitors.Any(v => v.Player == carol.UserId), Is.False);
        });

        var readersAfter = (await db.GetGuidebookReadersAsync(now.AddDays(-1), now, page)).Single().Readers;
        Assert.That(readersAfter - readersBefore, Is.EqualTo(2), "Alice and Bob read the page; Carol left no visit.");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PruneDropsOldVisitsUnlessKeptForever()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var system = server.System<WGGuideSignalsSystem>();
        var player = Guid.NewGuid();
        var now = DateTime.UtcNow;

        await server.WaitPost(() => server.CfgMan.SetCVar(WGGuidebookServerCVars.VisitLogDays, 0));
        await db.AddGuidebookVisitsAsync(new List<WGGuideVisit>
        {
            new(player, "WGTestPage", now.AddDays(-200), 10),
            new(player, "WGTestPage", now.AddDays(-1), 15),
        });

        var pruned = Task.FromResult(0);
        await server.WaitPost(() => pruned = system.PruneVisitsAsync(now));
        Assert.That(await pruned, Is.Zero);
        Assert.That(await db.GetGuidebookPlayerVisitsAsync(player, null, 10), Has.Count.EqualTo(2), "0 keeps every visit.");

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGGuidebookServerCVars.VisitLogDays, 90);
            pruned = system.PruneVisitsAsync(now);
        });
        Assert.That(await pruned, Is.GreaterThanOrEqualTo(1));

        var left = await db.GetGuidebookPlayerVisitsAsync(player, null, 10);
        Assert.That(left.Select(v => v.Seconds), Is.EqualTo(new[] { 15 }), "Only the visit inside 90 days stays.");

        await pair.CleanReturnAsync();
    }
}
