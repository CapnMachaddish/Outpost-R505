#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Content.Client._WG.Guidebook;
using Content.Client._WG.Guidebook.Editing;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Guidebook;
using Content.Server._WG.Guidebook.Account;
using Content.Server._WG.Guidebook.Editing;
using Content.Server._WG.UploadCache;
using Content.Server.Database;
using Content.Shared._WG.Guidebook.Editing;
using Content.Shared._WG.Guidebook.Markdown;
using Content.Shared._WG.UploadCache;
using Content.Shared.Guidebook;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using WGUploadCacheManager = Content.Client._WG.UploadCache.WGUploadCacheManager;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>
/// Suggested page edits: who may send one, what a valid one is, the hash both sides share, when an edit goes stale, the
/// review diff, and a suggestion going live, being replaced and being rejected.
/// </summary>
[TestFixture]
public sealed class WGGuidebookEditingTest
{
    private const string Page = "WGGuideWriting";

    [Test]
    public void EligibilityFollowsPlaytimeAndLimit()
    {
        var hours = TimeSpan.FromHours(20);
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideEditRules.Eligibility(false, true, hours, 600, 0, 5), Is.EqualTo(WGGuideEditBlock.Disabled));
            Assert.That(WGGuideEditRules.Eligibility(true, false, null, 600, 0, 5), Is.EqualTo(WGGuideEditBlock.Loading));
            Assert.That(WGGuideEditRules.Eligibility(true, false, TimeSpan.FromMinutes(599), 600, 0, 5), Is.EqualTo(WGGuideEditBlock.Playtime));
            Assert.That(WGGuideEditRules.Eligibility(true, false, TimeSpan.FromMinutes(600), 600, 4, 5), Is.EqualTo(WGGuideEditBlock.None));
            Assert.That(WGGuideEditRules.Eligibility(true, false, hours, 600, 5, 5), Is.EqualTo(WGGuideEditBlock.DailyLimit));
            Assert.That(WGGuideEditRules.Eligibility(true, true, TimeSpan.Zero, 600, 50, 5), Is.EqualTo(WGGuideEditBlock.None),
                "Staff skip the floor and the limit.");
            Assert.That(WGGuideEditRules.Eligibility(true, true, null, 600, 0, 5), Is.EqualTo(WGGuideEditBlock.None),
                "Staff don't wait for their playtime to load.");
            Assert.That(WGGuideEditRules.MinutesLeft(TimeSpan.FromMinutes(599.5), 600), Is.EqualTo(1));
            Assert.That(WGGuideEditRules.MinutesLeft(hours, 600), Is.Zero);
        });
    }

    [Test]
    public void ValidationChecksTextAndSummary()
    {
        const string original = "# Page\n\nText.\n";
        const string edited = "# Page\n\nBetter **text**.\n";
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideEditRules.Validate(edited, original, "Clearer wording"), Is.Null);
            Assert.That(WGGuideEditRules.Validate(original.Replace("\n", "\r\n"), original, "x"),
                Is.EqualTo("wg-guidebook-edit-error-unchanged"), "Line endings alone are no change.");
            Assert.That(WGGuideEditRules.Validate(edited, original, "  "), Is.EqualTo("wg-guidebook-edit-error-no-summary"));
            Assert.That(WGGuideEditRules.Validate(edited, original, new string('a', WGGuideEditRules.MaxSummary + 1)),
                Is.EqualTo("wg-guidebook-edit-error-summary-long"));
            Assert.That(WGGuideEditRules.Validate(" \n", original, "x"), Is.EqualTo("wg-guidebook-edit-error-empty"));
            Assert.That(WGGuideEditRules.Validate(new string('é', WGGuideEditRules.MaxTextBytes / 2 + 1), original, "x"),
                Is.EqualTo("wg-guidebook-edit-error-too-long"), "The cap counts UTF-8 bytes.");
        });
    }

    [Test]
    public void HashMatchesTheClient()
    {
        var samples = new[]
        {
            string.Empty,
            "<Document>\n# Writing guide pages\n</Document>\n",
            "Plain [bold]text[/bold] with ünïcode and a surrogate 🛰.",
        };

        foreach (var sample in samples)
        {
            Assert.That(WGGuideTextHash.Hash(sample), Is.EqualTo(WGGuidePageText.Hash(sample)), $"Hash of {sample}");
        }

        const string lf = "<Document>\nA\nB\n</Document>\n";
        var crlf = lf.Replace("\n", "\r\n");
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideTextHash.ContentHash(crlf), Is.EqualTo(WGGuideTextHash.ContentHash(lf)));
            Assert.That(WGGuideTextHash.ContentHash("\uFEFF" + lf), Is.EqualTo(WGGuideTextHash.ContentHash(lf)));
            Assert.That(WGGuideTextHash.ContentHash(lf), Is.EqualTo(WGGuidePageText.Hash(lf).ToString("x16")),
                "LF text hashes as the client hashes an uploaded page.");
            Assert.That(WGGuideTextHash.IsHash(WGGuideTextHash.ContentHash(lf)));
            Assert.That(WGGuideTextHash.IsHash("not a hash"), Is.False);
        });
    }

    [Test]
    public void StaleDecision()
    {
        const string base1 = "000000000000000a";
        const string base2 = "000000000000000b";
        const string text = "000000000000000c";
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideEditRules.CheckLive("approved", base1, text, null), Is.EqualTo(WGGuideRevisionCheck.Keep),
                "Nothing is decided without the shipped page.");
            Assert.That(WGGuideEditRules.CheckLive("approved", base1, text, base1), Is.EqualTo(WGGuideRevisionCheck.Keep));
            Assert.That(WGGuideEditRules.CheckLive("approved", base1, text, base2), Is.EqualTo(WGGuideRevisionCheck.Stale));
            Assert.That(WGGuideEditRules.CheckLive("merged", base1, text, base2), Is.EqualTo(WGGuideRevisionCheck.Retire));
            Assert.That(WGGuideEditRules.CheckLive("merged", base1, text, text), Is.EqualTo(WGGuideRevisionCheck.Retire));
            Assert.That(WGGuideEditRules.CheckLive("approved", base1, text, text), Is.EqualTo(WGGuideRevisionCheck.Retire));
            Assert.That(WGGuideEditRules.PendingIsStale(base1, base1), Is.False);
            Assert.That(WGGuideEditRules.PendingIsStale(base1, base2));
            Assert.That(WGGuideEditRules.PendingIsStale(base1, null), Is.False);
        });
    }

    [Test]
    public void LineDiffMarksChanges()
    {
        var diff = WGGuideLineDiff.Diff("a\nb\nc\nd", "a\nc\nx\nd");
        Assert.That(diff, Is.EqualTo(new[]
        {
            new WGGuideDiffLine(WGGuideDiffKind.Same, "a"),
            new WGGuideDiffLine(WGGuideDiffKind.Removed, "b"),
            new WGGuideDiffLine(WGGuideDiffKind.Same, "c"),
            new WGGuideDiffLine(WGGuideDiffKind.Added, "x"),
            new WGGuideDiffLine(WGGuideDiffKind.Same, "d"),
        }));

        Assert.Multiple(() =>
        {
            Assert.That(WGGuideLineDiff.Diff("a\r\nb", "a\nb").All(l => l.Kind == WGGuideDiffKind.Same));
            Assert.That(WGGuideLineDiff.Diff(string.Empty, "a\nb").Select(l => l.Kind),
                Is.EqualTo(new[] { WGGuideDiffKind.Added, WGGuideDiffKind.Added }));
        });
    }

    [Test]
    public void LinkSuggestionsSkipMarkup()
    {
        const string text =
            "# Glossary heading\n\n" +
            "<GuideEntityEmbed Entity=\"X\" Caption=\"Glossary\"/>\n" +
            "See the [Shipyard](Shipyard), `Glossary` and [the Lore](lore:Glossary) and the glossary for words.\n";
        var pages = new[] { ("WGGlossary", "Glossary"), ("Shipyard", "Shipyard"), ("Self", "Words") };

        var found = WGGuideEditorMarkup.LinkSuggestions(text, pages, "Self", new[] { "Shipyard" });
        Assert.That(found, Has.Count.EqualTo(1));
        Assert.That(text.Substring(found[0].Start, found[0].Length), Is.EqualTo("glossary"),
            "Only the plain-text use is offered, not the heading, caption, code span or a link's target.");

        Assert.Multiple(() =>
        {
            Assert.That(WGGuideEditorMarkup.AcceptSuggestion(text, found[0], true), Does.Contain("and the [glossary](WGGlossary) for words"));
            Assert.That(WGGuideEditorMarkup.AcceptSuggestion(text, found[0], false),
                Does.Contain("the [textlink=\"glossary\" link=\"WGGlossary\"] for words"), "An old .xml page keeps bracket links.");
            Assert.That(WGGuideEditorMarkup.Link("a=b", "Page", false, true), Is.EqualTo("[textlink=\"a=b\" link=\"Page\"]"),
                "A label Markdown can't hold falls back to the tag.");
            Assert.That(WGGuideEditorMarkup.Link("Kyphrus", "Kyphrus", true, true), Is.EqualTo("[Kyphrus](lore:Kyphrus)"));
            Assert.That(WGGuideEditorMarkup.Callout("One\nTwo", 0, 7, "TIP", "x").Text, Is.EqualTo("> [!TIP]\n> One\n> Two"));
        });
    }

    /// <summary>The markup check refuses what the parser would, and passes every shipped page on both sides.</summary>
    [Test]
    public async Task MarkupCheckFollowsTheParser()
    {
        var page = new ResPath("/ServerInfo/Test.md");
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideEditRules.CheckMarkup("# Title\n\n**Bold** and [a link](WGGlossary).\n", page), Is.Null);
            Assert.That(WGGuideEditRules.CheckMarkup("# Heading with <angle> words\n\nText.\n", page), Is.Null,
                "A heading line shows as typed.");
            Assert.That(WGGuideEditRules.CheckMarkup("# Title\n\n<Box>\nNever closed.\n", page),
                Is.EqualTo("wg-guidebook-edit-error-markup-tag"));
            Assert.That(WGGuideEditRules.CheckMarkup("<Box>\n  a\n</Steps>\n", page), Is.EqualTo("wg-guidebook-edit-error-markup-tag"));
            Assert.That(WGGuideEditRules.CheckMarkup("<Box Margin=4>a</Box>\n", page), Is.EqualTo("wg-guidebook-edit-error-markup-tag"));
            Assert.That(WGGuideEditRules.CheckMarkup("Text <!-- never closed\n", page), Is.EqualTo("wg-guidebook-edit-error-markup-comment"));
            Assert.That(WGGuideEditRules.CheckMarkup("A [ stray bracket.\n", page), Is.EqualTo("wg-guidebook-edit-error-markup-text"));
            Assert.That(WGGuideEditRules.CheckMarkup("An escaped \\[ bracket.\n", page), Is.Null);
            Assert.That(WGGuideEditRules.CheckMarkup("<NoSuchTag/>\n", page, name => name == "Document"),
                Is.EqualTo("wg-guidebook-edit-error-markup-unknown"));
        });

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var serverRes = pair.Server.ResolveDependency<IResourceManager>();
        var serverProto = pair.Server.ResolveDependency<IPrototypeManager>();
        await pair.Server.WaitAssertion(() =>
        {
            foreach (var entry in serverProto.EnumeratePrototypes<GuideEntryPrototype>())
            {
                if (!serverRes.ContentFileExists(entry.Text))
                    continue;

                var markup = WGGuidePageSource.Read(serverRes, entry.Text);
                Assert.That(WGGuideMarkupCheck.Check(markup), Is.EqualTo(WGGuideMarkupProblem.None), $"{entry.ID} ({entry.Text}) on the server");
            }
        });

        var clientRes = pair.Client.ResolveDependency<IResourceManager>();
        var clientProto = pair.Client.ResolveDependency<IPrototypeManager>();
        var pages = pair.Client.System<WGGuidebookPages>();
        await pair.Client.WaitAssertion(() =>
        {
            foreach (var entry in clientProto.EnumeratePrototypes<GuideEntryPrototype>())
            {
                if (!clientRes.ContentFileExists(entry.Text))
                    continue;

                var markup = WGGuidePageSource.Read(clientRes, entry.Text);
                Assert.That(WGGuideMarkupCheck.Check(markup, pages.IsTag), Is.EqualTo(WGGuideMarkupProblem.None),
                    $"{entry.ID} ({entry.Text}) on the client");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// An upload at <c>&lt;EntryId&gt;.md</c> replaces a Markdown page; one that doesn't parse is ignored for the shipped
    /// page, with nothing logged above debug.
    /// </summary>
    [Test]
    public async Task OverrideReplacesPageAndBadOneFallsBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var cache = client.ResolveDependency<WGUploadCacheManager>();
        var proto = client.ResolveDependency<IPrototypeManager>();
        var pages = client.System<WGGuidebookPages>();

        const string good = "# Writing guide pages\n\nAn **approved** edit.\n";
        const string bad = "# Writing guide pages\n\n<Box>\nNever closed.\n";

        await client.WaitAssertion(() =>
        {
            var entry = proto.Index<GuideEntryPrototype>(Page);
            var upload = WGGuidebookPages.UploadPath(entry);
            Assert.That(upload, Is.EqualTo(new ResPath("/Uploaded/guidebook/" + Page + ".md")));

            Mount(cache, upload, good);
            pages.Invalidate(Page);
            var page = pages.Get(entry);
            Assert.Multiple(() =>
            {
                Assert.That(page.Uploaded, "The upload replaces the page.");
                Assert.That(page.Source, Is.EqualTo(upload));
                Assert.That(page.Stored, Is.EqualTo(good));
                Assert.That(page.Text, Does.Contain("[bold]approved[/bold]"), "The upload is read as Markdown.");
            });

            Mount(cache, upload, bad);
            pages.Invalidate(Page);
            page = pages.Get(entry);
            Assert.Multiple(() =>
            {
                Assert.That(page.Uploaded, Is.False, "An upload that doesn't parse gives way to the shipped page.");
                Assert.That(page.Source, Is.EqualTo(entry.Text));
                Assert.That(pages.Get(entry), Is.SameAs(page), "The refused upload isn't read again on every open.");
            });

            // Drop the uploads so the pooled client shows the shipped page again.
            cache.Apply(new WGUploadManifestEvent());
            pages.Invalidate(Page);
            Assert.That(pages.Get(entry).Uploaded, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Mounts a file on the client as if the server had shared it.</summary>
    private static void Mount(WGUploadCacheManager cache, ResPath path, string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        var hash = WGUploadCache.Hash(data);
        var manifest = new WGUploadManifestEvent();
        manifest.Files.Add(new WGUploadEntry
        {
            Path = "guidebook/" + path.Filename,
            Hash = hash,
            Size = data.Length,
        });
        cache.Apply(manifest);
        cache.Receive(hash, data);
    }

    /// <summary>A suggestion that doesn't parse once turned into markup is refused before it is stored.</summary>
    [Test]
    public async Task BrokenMarkdownSuggestionIsRefused()
    {
        await using var pair = await PoolManager.GetServerClient();
        var edits = pair.Server.System<WGGuideEditSystem>();
        await Await(pair, () => edits.Ready);

        var (id, error) = await Await(pair, () => edits.StoreSuggestionAsync(Guid.NewGuid(), "Tess", Page,
            "# Writing guide pages\n\n<Collapsible Title=\"Open\">\nNever closed.\n", "Broken", null));
        Assert.Multiple(() =>
        {
            Assert.That(id, Is.Zero);
            Assert.That(error, Is.EqualTo("wg-guidebook-edit-error-markup-tag"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The panel's suggest path runs the game's checks, and a licence agreement is recorded for an offline player.</summary>
    [Test]
    public async Task PanelSuggestionChecksTheAuthor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var edits = server.System<WGGuideEditSystem>();
        var account = server.System<WGGuidebookAccountSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var author = Guid.NewGuid();
        const string text = "# Writing guide pages\n\nA suggestion from the **web**.\n";

        await Await(pair, () => edits.Ready);
        var baseHash = edits.ShippedHash(Page)!;
        var floor = server.CfgMan.GetCVar(WGGuideEditCVars.MinPlaytimeMinutes);

        var (_, playtime) = await Await(pair, () => edits.SuggestFromPanelAsync(author, "Web", Page, baseHash, text, "Web edit"));
        Assert.That(playtime, Is.EqualTo("wg-guidebook-edit-error-playtime"), "An offline player with no playtime is below the floor.");

        await server.WaitPost(() => server.CfgMan.SetCVar(WGGuideEditCVars.MinPlaytimeMinutes, 0));
        try
        {
            var eligibility = await Await(pair, () => edits.EligibilityAsync(author));
            Assert.Multiple(() =>
            {
                Assert.That(eligibility.Block, Is.EqualTo(WGGuideEditBlock.None));
                Assert.That(eligibility.LicenseAgreed, Is.False);
                Assert.That(eligibility.Remaining, Is.EqualTo(server.CfgMan.GetCVar(WGGuideEditCVars.DailyLimit)));
            });

            var (_, license) = await Await(pair, () => edits.SuggestFromPanelAsync(author, "Web", Page, baseHash, text, "Web edit"));
            Assert.That(license, Is.EqualTo("wg-guidebook-edit-error-license"));

            // The player has never been online: the agreement goes straight into their stored account data.
            Assert.That(await Await(pair, () => account.AgreeLicenseAsync(author)), Is.True);
            Assert.That(await Await(pair, () => account.LicenseAgreedAsync(author)), Is.True);
            var json = await db.GetGuidebookPlayerDataAsync(author);
            Assert.That(json, Is.Not.Null);
            var stored = WGGuideAccountSerializer.Deserialize(json!);
            Assert.Multiple(() =>
            {
                Assert.That(stored!.LicenseAgreed);
                Assert.That(stored.LicenseAgreedAt, Is.Not.Null);
            });

            var (_, stale) = await Await(pair, () => edits.SuggestFromPanelAsync(author, "Web", Page, "0123456789abcdef", text, "Web edit"));
            Assert.That(stale, Is.EqualTo("wg-guidebook-edit-error-stale"), "A base the server's page doesn't match is refused.");

            var (id, error) = await Await(pair, () => edits.SuggestFromPanelAsync(author, "Web", Page, baseHash, text, "Web edit"));
            Assert.That(error, Is.Null);
            var revision = await db.GetGuidebookRevisionAsync(id);
            Assert.Multiple(() =>
            {
                Assert.That(revision!.Status, Is.EqualTo(WGGuideRevisionStatusIds.Pending));
                Assert.That(revision.AuthorUserId, Is.EqualTo(author));
                Assert.That(revision.BaseHash, Is.EqualTo(baseHash));
                Assert.That(revision.Text, Is.EqualTo(text));
            });

            Assert.That((await Await(pair, () => edits.DecideAsync(id, false, null, "Test", null))).Outcome,
                Is.EqualTo(WGGuideDecideOutcome.Done));
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGGuideEditCVars.MinPlaytimeMinutes, floor));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Staff, here an offline admin with no guidebook flag, skip the playtime floor and the daily limit; a player who isn't
    /// staff is refused for each as before. Staff still agree to the licence.
    /// </summary>
    [Test]
    public async Task StaffSkipTheLimits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var edits = server.System<WGGuideEditSystem>();
        var account = server.System<WGGuidebookAccountSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var staff = Guid.NewGuid();
        var player = Guid.NewGuid();
        const string text = "# Writing guide pages\n\nA suggestion from **staff**.\n";

        await Await(pair, () => edits.Ready);
        var baseHash = edits.ShippedHash(Page)!;
        var floor = server.CfgMan.GetCVar(WGGuideEditCVars.MinPlaytimeMinutes);
        var limit = server.CfgMan.GetCVar(WGGuideEditCVars.DailyLimit);

        // An admin row with no flags: staff, but not a reviewer.
        await db.AddAdminAsync(new Admin { UserId = staff, Flags = new List<AdminFlag>() });
        try
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGGuideEditCVars.MinPlaytimeMinutes, 600));
            var below = await Await(pair, () => edits.EligibilityAsync(player));
            var staffBelow = await Await(pair, () => edits.EligibilityAsync(staff));
            Assert.Multiple(() =>
            {
                Assert.That(below.Block, Is.EqualTo(WGGuideEditBlock.Playtime), "No playtime is below the floor.");
                Assert.That(below.Staff, Is.False);
                Assert.That(staffBelow.Block, Is.EqualTo(WGGuideEditBlock.None), "Staff skip the floor.");
                Assert.That(staffBelow.Staff);
                Assert.That(staffBelow.Reviewer, Is.False, "Staff need no guidebook flag.");
                Assert.That(staffBelow.MinutesLeft, Is.Zero);
                Assert.That(staffBelow.Remaining, Is.EqualTo(-1));
            });

            var (_, playtime) = await Await(pair, () => edits.SuggestFromPanelAsync(player, "Player", Page, baseHash, text, "Edit"));
            Assert.That(playtime, Is.EqualTo("wg-guidebook-edit-error-playtime"));

            var (_, license) = await Await(pair, () => edits.SuggestFromPanelAsync(staff, "Staff", Page, baseHash, text, "Edit"));
            Assert.That(license, Is.EqualTo("wg-guidebook-edit-error-license"), "Staff still agree to the licence.");

            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGGuideEditCVars.MinPlaytimeMinutes, 0);
                server.CfgMan.SetCVar(WGGuideEditCVars.DailyLimit, 0);
            });
            Assert.That((await Await(pair, () => edits.EligibilityAsync(player))).Block, Is.EqualTo(WGGuideEditBlock.DailyLimit));
            var (_, daily) = await Await(pair, () => edits.SuggestFromPanelAsync(player, "Player", Page, baseHash, text, "Edit"));
            Assert.That(daily, Is.EqualTo("wg-guidebook-edit-error-daily"));

            Assert.That(await Await(pair, () => account.AgreeLicenseAsync(staff)), Is.True);
            var (id, error) = await Await(pair, () => edits.SuggestFromPanelAsync(staff, "Staff", Page, baseHash, text, "Edit"));
            Assert.That(error, Is.Null, "Staff skip the daily limit.");
            Assert.That((await Await(pair, () => edits.DecideAsync(id, false, null, "Test", null))).Outcome,
                Is.EqualTo(WGGuideDecideOutcome.Done));
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGGuideEditCVars.MinPlaytimeMinutes, floor);
                server.CfgMan.SetCVar(WGGuideEditCVars.DailyLimit, limit);
            });
            await db.RemoveAdminAsync(new NetUserId(staff));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SuggestionGoesLiveIsReplacedAndRejected()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var edits = server.System<WGGuideEditSystem>();
        var uploads = server.System<WGUploadCacheSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var res = server.ResolveDependency<IResourceManager>();
        var author = Guid.NewGuid();
        var reviewer = Guid.NewGuid();
        var upload = new ResPath("/Uploaded/guidebook/" + Page + ".md");
        var relative = edits.PageUploadPath(Page);

        await Await(pair, () => edits.Ready);
        Assert.That(edits.CanReadShipped, "A dev server reads Resources/ServerInfo.");
        Assert.That(edits.IsLocked(Page), Is.False);
        Assert.That(relative, Is.EqualTo(new ResPath("guidebook/" + Page + ".md")), "A Markdown page's edit is served as .md.");

        var first = "# Writing guide pages\n\nFirst *suggestion*.\n";
        var second = "# Writing guide pages\n\nSecond **suggestion**.\n";

        var (a, error) = await Await(pair, () => edits.StoreSuggestionAsync(author, "Tess", Page, first.Replace("\n", "\r\n"), "First", null));
        Assert.That(error, Is.Null);
        var stored = await db.GetGuidebookRevisionAsync(a);
        Assert.Multiple(() =>
        {
            Assert.That(stored!.Status, Is.EqualTo(WGGuideRevisionStatus.Pending));
            Assert.That(stored.Text, Is.EqualTo(first), "Stored with LF line endings.");
            Assert.That(stored.BaseHash, Is.EqualTo(edits.ShippedHash(Page)));
        });

        var (_, again) = await Await(pair, () => edits.StoreSuggestionAsync(author, "Tess", Page, first, "Again", null));
        Assert.That(again, Is.Null, "A second suggestion from the same text is still a suggestion.");

        var approved = await Await(pair, () => edits.DecideAsync(a, true, reviewer, "Mod", "Thanks"));
        Assert.That(approved.Outcome, Is.EqualTo(WGGuideDecideOutcome.Done));
        Assert.Multiple(async () =>
        {
            Assert.That((await db.GetGuidebookLiveRevisionsAsync()).Where(r => r.Page == Page).Select(r => r.Id), Is.EqualTo(new[] { a }));
            Assert.That(edits.LiveRevision(Page), Is.EqualTo(a));
            Assert.That(uploads.Files, Does.Contain(relative));
            Assert.That(Read(res, upload), Is.EqualTo(first));
        });

        var (b, _) = await Await(pair, () => edits.StoreSuggestionAsync(Guid.NewGuid(), "Rook", Page, second, "Second", null));
        Assert.That((await Await(pair, () => edits.DecideAsync(b, true, reviewer, "Mod", null))).Outcome, Is.EqualTo(WGGuideDecideOutcome.Done));
        Assert.Multiple(async () =>
        {
            Assert.That((await db.GetGuidebookLiveRevisionsAsync()).Where(r => r.Page == Page).Select(r => r.Id), Is.EqualTo(new[] { b }));
            Assert.That((await db.GetGuidebookRevisionAsync(a))!.Status, Is.EqualTo(WGGuideRevisionStatus.Superseded));
            Assert.That(Read(res, upload), Is.EqualTo(second));
        });

        var contributors = await Await(pair, () => edits.ContributorsAsync(Page));
        Assert.That(contributors.Select(c => c.Name), Is.SupersetOf(new[] { "Tess", "Rook" }), "A superseded edit still credits its writer.");

        Assert.That((await Await(pair, () => edits.DecideAsync(a, true, reviewer, "Mod", null))).Outcome,
            Is.EqualTo(WGGuideDecideOutcome.WrongStatus));

        var rejected = await Await(pair, () => edits.DecideAsync(b, false, reviewer, "Mod", "Reverted"));
        Assert.That(rejected.Outcome, Is.EqualTo(WGGuideDecideOutcome.Done));
        Assert.Multiple(async () =>
        {
            Assert.That((await db.GetGuidebookLiveRevisionsAsync()).Where(r => r.Page == Page), Is.Empty);
            Assert.That(edits.LiveRevision(Page), Is.Null);
            Assert.That(uploads.Files, Does.Not.Contain(relative));
            Assert.That(res.ContentFileExists(upload), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static string Read(IResourceManager res, ResPath path)
    {
        using var stream = res.ContentFileRead(path);
        using var reader = new System.IO.StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static async Task Await(TestPair pair, Func<Task> start)
    {
        await Await(pair, async () =>
        {
            await start();
            return true;
        });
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
