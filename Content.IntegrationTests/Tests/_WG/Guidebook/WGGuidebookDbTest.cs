#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Guidebook;
using Content.Server.Database;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>
/// The guidebook tables: player settings, daily page totals and search misses that add up, votes that replace each
/// other, and suggested edits through review and going live.
/// </summary>
[TestFixture]
[TestOf(typeof(ServerDbManager))]
public sealed class WGGuidebookDbTest
{
    private static readonly DateTime Day = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private static string Unique(string prefix)
    {
        return prefix + Guid.NewGuid().ToString("N");
    }

    [Test]
    public async Task PlayerDataRoundTripsAndOverwrites()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var user = Guid.NewGuid();

        Assert.That(await db.GetGuidebookPlayerDataAsync(user), Is.Null, "A new player has no settings.");

        await db.SaveGuidebookPlayerDataAsync(user, "{\"favorites\":[\"Engineering\"]}");
        Assert.That(await db.GetGuidebookPlayerDataAsync(user), Is.EqualTo("{\"favorites\":[\"Engineering\"]}"));

        await db.SaveGuidebookPlayerDataAsync(user, "{\"favorites\":[]}");
        Assert.Multiple(async () =>
        {
            Assert.That(await db.GetGuidebookPlayerDataAsync(user), Is.EqualTo("{\"favorites\":[]}"), "A save replaces the last one.");
            Assert.That(await db.GetGuidebookPlayerDataAsync(Guid.NewGuid()), Is.Null, "Settings are per player.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PageStatsAndSearchMissesAddUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var page = Unique("WGTestPage");
        var other = Unique("WGTestPage");
        var term = Unique("t");

        await db.AddGuidebookPageStatsAsync(Day.AddHours(3), new List<WGGuidePageStatDelta>
        {
            new(page, 2, 1, 30),
            new(other, 1, 1, 5),
        });
        await db.AddGuidebookPageStatsAsync(Day.AddHours(20), new List<WGGuidePageStatDelta> { new(page, 3, 2, 45) });
        await db.AddGuidebookPageStatsAsync(Day.AddDays(1), new List<WGGuidePageStatDelta> { new(page, 1, 1, 10) });

        var first = await db.GetGuidebookPageStatsAsync(Day, Day, page);
        Assert.That(first, Has.Count.EqualTo(1), "Two calls on one day share a row.");
        Assert.Multiple(() =>
        {
            Assert.That(first[0].Day, Is.EqualTo(Day));
            Assert.That(first[0].Views, Is.EqualTo(5));
            Assert.That(first[0].UniquePlayers, Is.EqualTo(3));
            Assert.That(first[0].Seconds, Is.EqualTo(75));
        });

        var both = await db.GetGuidebookPageStatsAsync(Day, Day.AddDays(1), page);
        Assert.That(both.Select(s => s.Views), Is.EqualTo(new[] { 5, 1 }), "Both ends of the range are included, oldest first.");

        var allPages = await db.GetGuidebookPageStatsAsync(Day, Day);
        Assert.That(allPages.Select(s => s.Page), Does.Contain(page).And.Contain(other));

        await db.AddGuidebookSearchMissesAsync(Day, new Dictionary<string, int> { [term] = 2 });
        await db.AddGuidebookSearchMissesAsync(Day.AddHours(5), new Dictionary<string, int> { [term] = 3 });
        await db.AddGuidebookSearchMissesAsync(Day.AddDays(1), new Dictionary<string, int> { [term] = 4 });

        var misses = await db.GetGuidebookSearchMissesAsync(Day, Day.AddDays(1), 1000);
        Assert.That(misses.Single(m => m.Term == term).Count, Is.EqualTo(9), "Counts add up within a day and across the range.");

        var oneDay = await db.GetGuidebookSearchMissesAsync(Day, Day, 1000);
        Assert.That(oneDay.Single(m => m.Term == term).Count, Is.EqualTo(5));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RatingsOverwriteAndTotalByHash()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var page = Unique("WGTestPage");
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();
        const string oldHash = "00000000000000aa";
        const string newHash = "00000000000000bb";

        Assert.That(await db.GetGuidebookRatingAsync(alice, page), Is.Null);

        await db.SetGuidebookRatingAsync(alice, page, oldHash, true, null);
        await db.SetGuidebookRatingAsync(bob, page, oldHash, false, "unclear");
        await db.SetGuidebookRatingAsync(carol, page, newHash, false, "outdated");

        // Alice votes again on the new text and changes her mind.
        await db.SetGuidebookRatingAsync(alice, page, newHash, false, "outdated");

        var alices = await db.GetGuidebookRatingAsync(alice, page);
        Assert.That(alices, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(alices!.PageHash, Is.EqualTo(newHash), "A second vote replaces the first.");
            Assert.That(alices.Helpful, Is.False);
            Assert.That(alices.Reason, Is.EqualTo("outdated"));
        });

        var totals = await db.GetGuidebookRatingTotalsAsync(page);
        Assert.That(totals.Select(t => t.PageHash), Is.EquivalentTo(new[] { oldHash, newHash }));

        var old = totals.Single(t => t.PageHash == oldHash);
        var current = totals.Single(t => t.PageHash == newHash);
        Assert.Multiple(() =>
        {
            Assert.That(old.Yes, Is.Zero, "Alice's first vote is gone.");
            Assert.That(old.No, Is.EqualTo(1));
            Assert.That(old.Reasons, Is.EquivalentTo(new Dictionary<string, int> { ["unclear"] = 1 }));
            Assert.That(current.Yes, Is.Zero);
            Assert.That(current.No, Is.EqualTo(2));
            Assert.That(current.Reasons, Is.EquivalentTo(new Dictionary<string, int> { ["outdated"] = 2 }));
        });

        var everyPage = await db.GetGuidebookRatingTotalsAsync();
        Assert.That(everyPage.Where(t => t.Page == page).Sum(t => t.No), Is.EqualTo(3));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RevisionsMoveThroughReviewAndGoLive()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var page = Unique("WGTestPage");
        var author = Guid.NewGuid();
        var second = Guid.NewGuid();
        var reviewer = Guid.NewGuid();
        var start = DateTime.UtcNow.AddMinutes(-1);

        WolfgateGuidebookRevision Edit(Guid user, string name, string text)
        {
            return new WolfgateGuidebookRevision
            {
                Page = page,
                AuthorUserId = user,
                AuthorName = name,
                BaseHash = "0123456789abcdef",
                Text = text,
                Summary = "Fixed a step",
                Created = DateTime.UtcNow,
            };
        }

        var a = await db.AddGuidebookRevisionAsync(Edit(author, "Tess", "<Document>A</Document>"));
        var b = await db.AddGuidebookRevisionAsync(Edit(author, "Tess", "<Document>B</Document>"));
        var c = await db.AddGuidebookRevisionAsync(Edit(second, "Rook", "<Document>C</Document>"));
        Assert.That(new[] { a, b, c }, Is.Unique);
        Assert.That(new[] { a, b, c }, Is.All.GreaterThan(0));

        var stored = await db.GetGuidebookRevisionAsync(a);
        Assert.That(stored, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(stored!.Text, Is.EqualTo("<Document>A</Document>"));
            Assert.That(stored.Status, Is.EqualTo(WGGuideRevisionStatus.Pending));
            Assert.That(stored.Live, Is.False);
            Assert.That(stored.Reviewed, Is.Null);
        });
        Assert.That(await db.GetGuidebookRevisionAsync(int.MaxValue), Is.Null);

        var pending = await db.GetGuidebookRevisionsAsync(WGGuideRevisionStatus.Pending, page, 10);
        Assert.That(pending.Select(r => r.Id), Is.EqualTo(new[] { c, b, a }), "Newest first.");
        Assert.That(await db.GetGuidebookRevisionsAsync(WGGuideRevisionStatus.Pending, page, 2), Has.Count.EqualTo(2));

        Assert.Multiple(async () =>
        {
            Assert.That(await db.CountGuidebookRevisionsSinceAsync(author, start), Is.EqualTo(2));
            Assert.That(await db.CountGuidebookRevisionsSinceAsync(author, DateTime.UtcNow.AddMinutes(1)), Is.Zero);
        });

        Assert.That(await db.SetGuidebookRevisionStatusAsync(a, WGGuideRevisionStatus.Approved, reviewer, "Mod", "Thanks", DateTime.UtcNow));
        Assert.That(await db.SetGuidebookRevisionStatusAsync(c, WGGuideRevisionStatus.Merged, reviewer, "Mod", null, DateTime.UtcNow));
        Assert.That(await db.SetGuidebookRevisionStatusAsync(b, WGGuideRevisionStatus.Rejected, reviewer, "Mod", "Duplicate", DateTime.UtcNow));
        Assert.That(await db.SetGuidebookRevisionStatusAsync(int.MaxValue, WGGuideRevisionStatus.Rejected, reviewer, "Mod", null, DateTime.UtcNow),
            Is.False);

        var reviewed = await db.GetGuidebookRevisionAsync(a);
        Assert.Multiple(() =>
        {
            Assert.That(reviewed!.Status, Is.EqualTo(WGGuideRevisionStatus.Approved));
            Assert.That(reviewed.ReviewerUserId, Is.EqualTo(reviewer));
            Assert.That(reviewed.ReviewNote, Is.EqualTo("Thanks"));
            Assert.That(reviewed.Reviewed, Is.Not.Null);
        });
        Assert.That(await db.GetGuidebookRevisionsAsync(WGGuideRevisionStatus.Pending, page, 10), Is.Empty);

        // Going live clears the edit that was live before it.
        Assert.That(await db.SetGuidebookRevisionLiveAsync(a, true));
        Assert.That(await db.SetGuidebookRevisionLiveAsync(c, true));
        var live = (await db.GetGuidebookLiveRevisionsAsync()).Where(r => r.Page == page).ToList();
        Assert.That(live, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(live[0].Id, Is.EqualTo(c));
            Assert.That(live[0].Text, Is.EqualTo("<Document>C</Document>"));
            Assert.That(live[0].BaseHash, Is.EqualTo("0123456789abcdef"));
        });
        Assert.That((await db.GetGuidebookRevisionAsync(a))!.Live, Is.False);

        Assert.That(await db.SetGuidebookRevisionLiveAsync(c, false));
        Assert.That((await db.GetGuidebookLiveRevisionsAsync()).Where(r => r.Page == page), Is.Empty);
        Assert.That(await db.SetGuidebookRevisionLiveAsync(int.MaxValue, true), Is.False);

        // Only approved and merged edits credit their author, once each.
        var authors = await db.GetGuidebookRevisionAuthorsAsync(page);
        Assert.That(authors, Is.EqualTo(new[]
        {
            new WGGuideRevisionAuthor(author, "Tess"),
            new WGGuideRevisionAuthor(second, "Rook"),
        }));

        await pair.CleanReturnAsync();
    }
}
