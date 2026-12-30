#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Guidebook;
using Content.Client._WG.Guidebook.UI;
using Content.Client._WG.LoreBook;
using Content.Client.UserInterface.Controls.FancyTree;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>Page data comes out of every guidebook page, and the contents tree lists each page once.</summary>
[TestFixture]
public sealed class WGGuidebookCoreTest
{
    private const string Sample =
        "<Document>\n" +
        "# First Heading\n" +
        "Some text with [textlink=\"a link\" link=\"TargetOne\"] and [lorelink=\"lore\" link=\"TargetLore\"].\n" +
        "<!-- # Commented Heading [textlink=\"hidden\" link=\"Hidden\"] -->\n" +
        "## Second: Heading\n" +
        "## Second: Heading\n" +
        "<GuideEntityEmbed Entity=\"SomeEntity\" Caption=\"x\"/>\n" +
        "- [textlink=\"again\" link=\"TargetOne\"]\n" +
        "</Document>\n";

    [Test]
    public void RecentListsOnlyNamedPages()
    {
        var recent = new ProtoId<GuideEntryPrototype>[] { "A", "Gone", "B", "A", "Blank", "C", "D" };
        string? Name(ProtoId<GuideEntryPrototype> id) => id.Id switch
        {
            "Gone" => null,
            "Blank" => null,
            _ => id.Id,
        };

        Assert.Multiple(() =>
        {
            Assert.That(WGGuidebookWindow.RecentShown(recent, 10, Name).Select(id => id.Id), Is.EqualTo(new[] { "A", "B", "C", "D" }),
                "a page with nothing to show was listed, or a page twice.");
            Assert.That(WGGuidebookWindow.RecentShown(recent, 2, Name).Select(id => id.Id), Is.EqualTo(new[] { "A", "B" }),
                "skipped pages count towards the limit.");
        });
    }

    [Test]
    public void SamplePageIsRead()
    {
        var page = new WGGuidePage("Sample", Sample, new Robust.Shared.Utility.ResPath("/Sample.xml"));

        Assert.Multiple(() =>
        {
            Assert.That(page.Headings.Select(h => (h.Level, h.Text, h.Slug)), Is.EqualTo(new[]
            {
                (1, "First Heading", "first-heading"),
                (2, "Second: Heading", "second-heading"),
                (2, "Second: Heading", "second-heading-2"),
            }));
            Assert.That(page.LinkTargets, Is.EqualTo(new[] { "TargetOne", "TargetLore" }));
            Assert.That(page.Links.Count(l => l.Lore), Is.EqualTo(1));
            Assert.That(page.EmbeddedEntities, Is.EqualTo(new[] { "SomeEntity" }));
            Assert.That(page.PlainText, Does.Contain("a link"));
            Assert.That(page.PlainText, Does.Not.Contain("textlink").And.Not.Contain("Document").And.Not.Contain("Hidden"));
        });
    }

    [Test]
    public void HashIsStable()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuidePageText.Hash(Sample), Is.EqualTo(WGGuidePageText.Hash(new string(Sample.ToCharArray()))));
            Assert.That(WGGuidePageText.Hash(Sample), Is.Not.EqualTo(WGGuidePageText.Hash(Sample + " ")));
            // FNV-1a 64 offset basis: fixed, so stored hashes stay valid across sessions.
            Assert.That(WGGuidePageText.Hash(string.Empty), Is.EqualTo(14695981039346656037UL));
        });
    }

    [Test]
    public async Task EveryPageHasData()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var pages = client.System<WGGuidebookPages>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var entry in prototypes.EnumeratePrototypes<GuideEntryPrototype>().Where(e => !lore.IsLore(e.ID)))
                {
                    var page = pages.Get(entry);
                    Assert.That(page.Missing, Is.False, $"{entry.ID} has no readable text at {entry.Text}.");
                    Assert.That(page.Hash, Is.EqualTo(WGGuidePageText.Hash(page.Stored)));
                    Assert.That(page.PlainText, Is.Not.Null);
                    Assert.That(page.Headings, Is.Not.Null);
                    Assert.That(page.LinkTargets, Is.Not.Null);
                    Assert.That(page.EmbeddedEntities, Is.Not.Null);
                    Assert.That(pages.Get(entry), Is.SameAs(page), $"{entry.ID} was read again instead of kept.");
                }

                Assert.That(pages.TryGet("MonolithRuleset", out var rules), "the ruleset page is missing.");
                Assert.That(rules!.Headings.Select(h => h.Text), Does.Contain("Wolfgate Rules"));
                Assert.That(rules.LinkTargets, Does.Contain("WGRuleConflictSixNewPlayers"));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TreeListsEachPageOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();

        await client.WaitAssertion(() =>
        {
            var entries = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
                .Where(e => !lore.IsLore(e.ID))
                .ToDictionary(e => new ProtoId<GuideEntryPrototype>(e.ID), e => (GuideEntry) e);
            var coreRule = ui.GetUIController<InfoUIController>().GetCoreRuleEntry().ID;

            var fancy = new FancyTree();
            var tree = new WGGuidebookTree(fancy);
            tree.Build(entries);

            var rows = fancy.Items.Select(i => ((GuideEntry) i.Metadata!).Id).ToList();
            Assert.That(rows, Is.Unique, "an entry has two rows.");

            // Walk the stock shape: roots are entries nothing lists, and a hidden entry hides what hangs under it.
            var listed = entries.Values.SelectMany(e => e.Children).Select(c => c.Id).ToHashSet();
            var expected = new HashSet<string>();
            var stack = new Stack<string>(entries.Keys.Select(k => k.Id).Where(id => !listed.Contains(id)));
            while (stack.Count > 0)
            {
                var id = stack.Pop();
                var entry = entries[id];
                if (entry.RuleEntry && entry.Id != coreRule || !expected.Add(id))
                    continue;

                foreach (var child in entry.Children.Where(c => entries.ContainsKey(c)))
                    stack.Push(child.Id);
            }

            Assert.That(rows, Is.EquivalentTo(expected));
            Assert.That(rows, Does.Contain(coreRule));
        });

        await pair.CleanReturnAsync();
    }
}
