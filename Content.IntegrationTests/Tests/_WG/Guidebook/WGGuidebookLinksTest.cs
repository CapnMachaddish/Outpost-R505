#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Guidebook;
using Content.Client._WG.Guidebook.Glossary;
using Content.Client._WG.Guidebook.Links;
using Content.Client._WG.Guidebook.Tags;
using Content.Client._WG.LoreBook;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Controls;
using Content.Client.Guidebook.Richtext;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>Guidebook links lead somewhere real, the glossary reads and marks pages safely, and the page tags parse.</summary>
[TestFixture]
public sealed class WGGuidebookLinksTest
{
    private static readonly WGGlossaryTerm[] SampleTerms =
    {
        new("thaler", new[] { "Thaler" }, "The sector's money."),
        new("ftl", new[] { "FTL" }, "A jump drive."),
        new("caelestinus central", new[] { "Caelestinus Central", "CC" }, "The central station."),
    };

    private static readonly WGGuideAutoLinkTitles SampleTitles = new(new[]
    {
        new WGGuideAutoLinkTitle("Atmospherics", "Atmospherics"),
        new WGGuideAutoLinkTitle("PowerStorage", "Power Storage"),
        new WGGuideAutoLinkTitle("Power", "Power", AutoLink: false),
        new WGGuideAutoLinkTitle("Vox", "Vox"),
        new WGGuideAutoLinkTitle("Bank", "Colossus Central Bank"),
        new WGGuideAutoLinkTitle("Piloting", "Piloting"),
        new WGGuideAutoLinkTitle("Cloning", "Cloning"),
        new WGGuideAutoLinkTitle("FtlTravel", "FTL Travel"),
    });

    private const string TagSample =
        "<Document>\n" +
        "# Tags\n" +
        "<Callout Kind=\"tip\">\n  A tip.\n</Callout>\n" +
        "<Callout Kind=\"warning\">\n  A warning.\n</Callout>\n" +
        "<Callout>\n  A note.\n</Callout>\n" +
        "<Collapsible Title=\"Closed\">\n  Hidden text.\n</Collapsible>\n" +
        "<Collapsible Title=\"Open\" Open=\"true\">\n  Shown text.\n</Collapsible>\n" +
        "<Steps>\n  <Box>One.</Box>\n  <Box>Two.</Box>\n  <Box>Three.</Box>\n</Steps>\n" +
        "<GuideImage Path=\"/Textures/Objects/Tools/emag.rsi\" State=\"icon\" Scale=\"2\" Caption=\"An emag\"/>\n" +
        "</Document>\n";

    [Test]
    public void FilterMarksOnlyPlainText()
    {
        const string page =
            "<Document>\n" +
            "<!-- thaler in a comment -->\n" +
            "# Thaler heading\n" +
            "<!-- WOLFGATE: marker -->## FTL heading\n" +
            "<GuideEntityEmbed Entity=\"Thaler\" Caption=\"Thaler\"/>\n" +
            "A [textlink=\"Thaler link\" link=\"Bank\"] and \\[bold\\] then [color=red]thalers here[/color] and thaler again.\n" +
            "Fly to CC by FTL, not cc or ftl. Caelestinus  Central is the same place.\n" +
            "</Document>\n";

        var marked = WGGlossaryFilter.Apply(page, SampleTerms);

        Assert.Multiple(() =>
        {
            Assert.That(marked, Does.Contain("<!-- thaler in a comment -->"));
            Assert.That(marked, Does.Contain("# Thaler heading\n"));
            Assert.That(marked, Does.Contain("## FTL heading\n"));
            Assert.That(marked, Does.Contain("<GuideEntityEmbed Entity=\"Thaler\" Caption=\"Thaler\"/>"));
            Assert.That(marked, Does.Contain("[textlink=\"Thaler link\" link=\"Bank\"]"));
            Assert.That(marked, Does.Contain("[color=red][wgterm=\"thalers\" key=\"thaler\"/] here[/color]"), "the first plain use isn't marked.");
            Assert.That(marked, Does.Contain("and thaler again"), "a second use was marked.");
            Assert.That(marked, Does.Contain("Fly to [wgterm=\"CC\" key=\"caelestinus central\"/] by [wgterm=\"FTL\" key=\"ftl\"/], not cc or ftl."));
            Assert.That(marked, Does.Contain("Caelestinus  Central is"), "a term already marked by another name was marked again.");
        });
    }

    [Test]
    public void FilterKeepsQuotedTagsAndMarkedTerms()
    {
        // A closing bracket inside a quoted value doesn't end its tag, and a term the page marked is its first use.
        const string page =
            "<Document>\n" +
            "<Collapsible Title=\"> thaler\">\n" +
            "A [textlink=\"] thaler\" link=\"Bank\"] then [wgterm=\"Thalers\" key=\"thaler\"/] and thaler again.\n" +
            "</Collapsible>\n" +
            "</Document>\n";

        Assert.That(WGGlossaryFilter.Apply(page, SampleTerms), Is.EqualTo(page));

        // A heading may start right after a tag, even one that follows text on the same line.
        const string compact = "<Document><Box>Money.</Box><Box># Thaler\n</Box></Document>";
        Assert.That(WGGlossaryFilter.Apply(compact, SampleTerms), Is.EqualTo(compact));
    }

    [Test]
    public void AutoLinksOnlyPlainText()
    {
        const string page =
            "<Document>\n" +
            "<!-- Piloting in a comment -->\n" +
            "# Piloting heading\n" +
            "<!-- WOLFGATE: marker -->## Cloning heading\n" +
            "<GuideEntityEmbed Entity=\"Cloning\" Caption=\"Cloning\"/>\n" +
            "Keys [keybind=\"Cloning\"/] and [wgterm=\"Cloning\" key=\"cloning\"/] and \\[Vox\\] stay.\n" +
            "A [textlink=\"Colossus Central Bank\" link=\"Bank\"] link, then Colossus Central Bank again.\n" +
            "Pilotings, SubPiloting, Piloting-like and piloting come before Piloting itself. Piloting again.\n" +
            "Power is plain, Power Storage links, Vox is short, Atmospherics is this page.\n" +
            "[color=red]Cloning here[/color] and Cloning again.\n" +
            "</Document>\n";

        var linked = WGGuideAutoLinkFilter.Apply(page, SampleTitles, "Atmospherics", new[] { "Bank" });

        Assert.Multiple(() =>
        {
            Assert.That(SampleTitles.Count, Is.EqualTo(6), "a short or opted-out title was kept.");
            Assert.That(linked, Does.Contain("<!-- Piloting in a comment -->"));
            Assert.That(linked, Does.Contain("# Piloting heading\n"));
            Assert.That(linked, Does.Contain("## Cloning heading\n"));
            Assert.That(linked, Does.Contain("<GuideEntityEmbed Entity=\"Cloning\" Caption=\"Cloning\"/>"));
            Assert.That(linked, Does.Contain("Keys [keybind=\"Cloning\"/] and [wgterm=\"Cloning\" key=\"cloning\"/] and \\[Vox\\] stay."));
            Assert.That(linked, Does.Contain("[textlink=\"Colossus Central Bank\" link=\"Bank\"] link, then Colossus Central Bank again."),
                "a page linked by hand was linked again.");
            Assert.That(linked, Does.Contain("Pilotings, SubPiloting, Piloting-like and piloting come before [textlink=\"Piloting\" link=\"Piloting\"] itself. Piloting again."),
                "a partial word or the wrong case was linked, or a mention twice.");
            Assert.That(linked, Does.Contain("Power is plain, [textlink=\"Power Storage\" link=\"PowerStorage\"] links, Vox is short, Atmospherics is this page."),
                "an opted-out title, a short title or the page's own title was linked.");
            Assert.That(linked, Does.Contain("[color=red][textlink=\"Cloning\" link=\"Cloning\"] here[/color] and Cloning again."));
            Assert.That(linked.Split("[textlink=").Length - 1, Is.EqualTo(4));
        });

        var shared = new WGGuideAutoLinkTitles(new[]
        {
            new WGGuideAutoLinkTitle("First", "Same Title"),
            new WGGuideAutoLinkTitle("Second", "Same Title"),
        });
        Assert.That(shared.Pattern, Is.Null, "a title two pages share was kept.");
        Assert.That(WGGuideAutoLinkFilter.Apply("Same Title", shared, "Other"), Is.EqualTo("Same Title"));

        // The window's order: automatic links, then the glossary, which leaves link text alone.
        var both = WGGlossaryFilter.Apply(WGGuideAutoLinkFilter.Apply("Plan FTL Travel by FTL.", SampleTitles, "Other"), SampleTerms);
        Assert.That(both, Is.EqualTo("Plan [textlink=\"FTL Travel\" link=\"FtlTravel\"] by [wgterm=\"FTL\" key=\"ftl\"/]."));
    }

    [Test]
    public void GlossaryLinesParse()
    {
        const string page =
            "<!-- - [bold]Hidden[/bold]: in a comment. -->\n<Document>\n## A\n" +
            "- [bold]ATM / Cash machine[/bold]: Deposits and withdraws thalers.\r\n" +
            "- [bold]Empty[/bold]:   \n" +
            "Not a term line.\n" +
            "</Document>\n";

        var terms = WGGlossary.Parse(page);
        Assert.That(terms, Has.Count.EqualTo(1));
        Assert.That(terms[0].Key, Is.EqualTo("atm"));
        Assert.That(terms[0].Names, Is.EqualTo(new[] { "ATM", "Cash machine" }));
        Assert.That(terms[0].Definition, Is.EqualTo("Deposits and withdraws thalers."));
    }

    [Test]
    public async Task LinksResolve()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var pages = client.System<WGGuidebookPages>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            var failures = new List<string>();
            foreach (var entry in prototypes.EnumeratePrototypes<GuideEntryPrototype>().Where(e => !lore.IsLore(e.ID)))
            {
                var page = pages.Get(entry);
                if (page.PlainText.Length == 0)
                    failures.Add($"{entry.ID} has an empty page at {entry.Text}.");

                foreach (var related in entry.Related)
                {
                    if (!prototypes.HasIndex(related))
                        failures.Add($"{entry.ID} lists a missing related page {related.Id}.");
                }

                foreach (var link in page.Links.Where(l => !l.Lore))
                {
                    var target = WGGuideLinkIndex.TargetId(link.Target);
                    var anchor = WGGuideLinkIndex.TargetAnchor(link.Target);
                    var targetPage = page;
                    if (target.Length > 0)
                    {
                        if (!prototypes.TryIndex<GuideEntryPrototype>(target, out var targetEntry))
                        {
                            failures.Add($"{entry.ID} links to a missing page {link.Target}.");
                            continue;
                        }

                        targetPage = pages.Get(targetEntry);
                    }

                    if (anchor != null && targetPage.Headings.All(h => h.Slug != anchor))
                        failures.Add($"{entry.ID} links to {link.Target}, which has no heading with that slug.");
                }
            }

            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GlossaryMarksEveryPageSafely()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var pages = client.System<WGGuidebookPages>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var parser = client.ResolveDependency<DocumentParsingManager>();

        List<WGGlossaryTerm> terms = new();
        await client.WaitAssertion(() =>
        {
            Assert.That(pages.TryGet(WGGlossary.EntryId, out var glossary), "the glossary entry is missing.");
            terms = WGGlossary.Parse(glossary!.Text);
            WGGlossary.SetTerms(terms);
            Assert.That(terms, Has.Count.GreaterThanOrEqualTo(20), "the glossary has too few terms.");
            Assert.That(terms.Where(t => t.Definition.Length == 0).Select(t => t.Key), Is.Empty, "terms with no definition.");
        });

        var ids = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
            .Where(e => !lore.IsLore(e.ID) && e.ID != WGGlossary.EntryId)
            .Select(e => e.ID)
            .ToList();
        var failures = new List<string>();
        var marked = 0;

        foreach (var id in ids)
        {
            await client.WaitAssertion(() =>
            {
                var page = pages.Get(prototypes.Index<GuideEntryPrototype>(id));
                var plain = new Document();
                var plainParsed = parser.TryAddMarkup(plain, page.Text) && Errors(plain).Count == 0;
                WGGuidePageControls.DeleteEmbeddedEntities(plain, client.EntMan);
                if (!plainParsed)
                    return;

                var filtered = WGGlossaryFilter.Apply(page.Text, terms);
                if (filtered != page.Text)
                    marked++;

                var document = new Document();
                if (!parser.TryAddMarkup(document, filtered) || Errors(document).Count > 0)
                    failures.Add($"{id} stops parsing once glossary terms are marked.");

                WGGuidePageControls.DeleteEmbeddedEntities(document, client.EntMan);
            });

            await client.WaitRunTicks(1);
        }

        Assert.Multiple(() =>
        {
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
            Assert.That(marked, Is.GreaterThan(0), "no page had a glossary term marked.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AutoLinksEveryPageSafely()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var pages = client.System<WGGuidebookPages>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var parser = client.ResolveDependency<DocumentParsingManager>();
        var loc = client.ResolveDependency<ILocalizationManager>();

        var ids = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
            .Where(e => !lore.IsLore(e.ID))
            .Select(e => e.ID)
            .ToList();

        WGGuideAutoLinkTitles titles = default!;
        List<WGGlossaryTerm> terms = new();
        await client.WaitAssertion(() =>
        {
            titles = new WGGuideAutoLinkTitles(ids
                .Select(id => prototypes.Index<GuideEntryPrototype>(id))
                .Select(e => new WGGuideAutoLinkTitle(e.ID, loc.GetString(e.Name), e.AutoLink)));
            if (pages.TryGet(WGGlossary.EntryId, out var glossary))
                terms = WGGlossary.Parse(glossary!.Text);
        });

        var failures = new List<string>();
        var linked = 0;
        foreach (var id in ids)
        {
            await client.WaitAssertion(() =>
            {
                var page = pages.Get(prototypes.Index<GuideEntryPrototype>(id));
                var plain = new Document();
                var plainParsed = parser.TryAddMarkup(plain, page.Text) && Errors(plain).Count == 0;
                WGGuidePageControls.DeleteEmbeddedEntities(plain, client.EntMan);
                if (!plainParsed)
                    return;

                var filtered = WGGuideAutoLinkFilter.Apply(page.Text, titles, id, page.LinkTargets.Select(WGGuideLinkIndex.TargetId));
                if (filtered != page.Text)
                    linked++;

                filtered = WGGlossaryFilter.Apply(filtered, terms);
                var document = new Document();
                if (!parser.TryAddMarkup(document, filtered) || Errors(document).Count > 0)
                    failures.Add($"{id} stops parsing once page titles are linked.");

                WGGuidePageControls.DeleteEmbeddedEntities(document, client.EntMan);
            });

            await client.WaitRunTicks(1);
        }

        Assert.Multiple(() =>
        {
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
            Assert.That(linked, Is.GreaterThan(0), "no page had a title linked.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PageTagsParse()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var parser = client.ResolveDependency<DocumentParsingManager>();
        var pages = client.System<WGGuidebookPages>();

        await client.WaitAssertion(() =>
        {
            var document = new Document();
            Assert.That(parser.TryAddMarkup(document, TagSample), "the tag sample doesn't parse.");
            Assert.That(Errors(document), Is.Empty, "the tag sample has a guidebook error in it.");

            var callouts = Find<Callout>(document);
            var collapsibles = Find<Collapsible>(document);
            var steps = Find<Steps>(document);
            var images = Find<GuideImage>(document);
            Assert.Multiple(() =>
            {
                Assert.That(callouts, Has.Count.EqualTo(3));
                Assert.That(collapsibles.Select(c => c.Open), Is.EqualTo(new[] { false, true }));
                Assert.That(steps, Has.Count.EqualTo(1));
                Assert.That(steps[0].ChildCount, Is.EqualTo(6), "each step has a number beside it.");
                Assert.That(images, Has.Count.EqualTo(1));
            });
            WGGuidePageControls.DeleteEmbeddedEntities(document, client.EntMan);

            Assert.That(pages.TryGet("WGGuideWriting", out var writing), "the writing guide entry is missing.");
            var guide = new Document();
            Assert.That(parser.TryAddMarkup(guide, writing!.Text), "the writing guide doesn't parse.");
            Assert.That(Errors(guide), Is.Empty, "the writing guide has a guidebook error in it.");
            WGGuidePageControls.DeleteEmbeddedEntities(guide, client.EntMan);
        });

        await pair.CleanReturnAsync();
    }

    private static List<T> Find<T>(Control control) where T : Control
    {
        var found = new List<T>();
        foreach (var child in control.Children)
        {
            if (child is T match)
                found.Add(match);

            found.AddRange(Find<T>(child));
        }

        return found;
    }

    private static List<GuidebookError> Errors(Control control)
    {
        return Find<GuidebookError>(control);
    }
}
