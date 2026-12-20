#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Guidebook;
using Content.Client._WG.Guidebook.Layout;
using Content.Client._WG.Guidebook.UI;
using Content.Client._WG.LoreBook;
using Content.Client.UserInterface.Controls.FancyTree;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>
/// The guide entries' own children and priority give the contents tree its sections in order, each page under one
/// parent, and the layout's hidden entries and icons name real entries.
/// </summary>
[TestFixture]
public sealed class WGGuidebookLayoutTest
{
    private static readonly ProtoId<WGGuideLayoutPrototype> DefaultLayout = "WGGuideLayoutDefault";

    /// <summary>The top level of the whole book, in display order.</summary>
    private static readonly string[] ExpectedRoots =
    {
        "NewPlayer",
        "MonolithRuleset",
        "WGGuideSectionCharacter",
        "WGGuideSectionShips",
        "WGGuideSectionEarning",
        "WGGuideSectionCombat",
        "Jobs",
        "WGHomestead",
        "References",
        "WGMappingGuide",
    };

    [Test]
    public async Task EntriesHaveOneParentEach()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var prototypes = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                var parents = new Dictionary<string, string>();
                foreach (var entry in prototypes.EnumeratePrototypes<GuideEntryPrototype>())
                {
                    foreach (var child in entry.Children)
                    {
                        Assert.That(prototypes.HasIndex(child), $"{entry.ID} lists {child}, which is no guide entry.");
                        var first = parents.TryAdd(child.Id, entry.ID);
                        Assert.That(first, $"{child} is a child of both {parents[child.Id]} and {entry.ID}.");
                    }
                }

                Assert.That(prototypes.HasIndex<WGGuideLayoutPrototype>(DefaultLayout), $"{DefaultLayout} is missing.");
                foreach (var layout in prototypes.EnumeratePrototypes<WGGuideLayoutPrototype>())
                {
                    foreach (var id in layout.Hide.Concat(layout.Icons.Keys))
                    {
                        Assert.That(prototypes.HasIndex<GuideEntryPrototype>(id), $"{layout.ID} names {id}, which is no guide entry.");
                    }
                }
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
        var layouts = client.System<WGGuideLayoutSystem>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            var entries = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
                .Where(e => !lore.IsLore(e.ID))
                .ToDictionary(e => new ProtoId<GuideEntryPrototype>(e.ID), e => (GuideEntry) e);
            var hidden = layouts.Layouts().SelectMany(l => l.Hide).ToHashSet();

            var fancy = new FancyTree();
            var tree = new WGGuidebookTree(fancy);
            tree.AddShaper(shape => layouts.Apply(shape));
            var visible = layouts.WithRules(tree.StockVisible);
            tree.Visibility = visible;
            tree.Build(entries);

            var shape = tree.Shape!;
            var rows = fancy.Items.Select(i => ((GuideEntry) i.Metadata!).Id).ToList();
            var expected = entries.Values.Where(e => visible(e) && !hidden.Contains(e.Id)).Select(e => e.Id).ToList();

            // How often each entry is reached from the roots, counting every list it sits in.
            var reached = new Dictionary<string, int>();
            var stack = new Stack<ProtoId<GuideEntryPrototype>>(shape.Roots.AsEnumerable().Reverse());
            while (stack.TryPop(out var id))
            {
                reached.TryGetValue(id.Id, out var count);
                reached[id.Id] = count + 1;
                if (count > 0 || !shape.Children.TryGetValue(id, out var children))
                    continue;

                foreach (var child in children)
                {
                    stack.Push(child);
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(shape.Roots.Select(r => r.Id), Is.EqualTo(ExpectedRoots), "the top level isn't the expected sections.");
                Assert.That(rows, Is.Unique, "an entry has two rows.");
                Assert.That(rows, Is.EquivalentTo(expected), "a page has no row, or a hidden page has one.");
                foreach (var row in rows)
                {
                    reached.TryGetValue(row, out var times);
                    Assert.That(times, Is.EqualTo(1), $"{row} is reached {times} times from the roots.");
                }

                Assert.That(rows, Does.Contain("MonolithRuleCoreOneCommonSense"), "single rules have no rows.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public void IconFallbackTakesFirstUsable()
    {
        var first = new SpriteSpecifier.Texture(new ResPath("/first.png"));
        var second = new SpriteSpecifier.Texture(new ResPath("/second.png"));
        var third = new SpriteSpecifier.Texture(new ResPath("/third.png"));
        var candidates = new SpriteSpecifier[] { first, second, third };

        Assert.Multiple(() =>
        {
            Assert.That(WGGuideLayoutSystem.FirstUsable(candidates, _ => true), Is.SameAs(first));
            Assert.That(WGGuideLayoutSystem.FirstUsable(candidates, c => c != first), Is.SameAs(second), "an unusable icon wasn't skipped.");
            Assert.That(WGGuideLayoutSystem.FirstUsable(candidates, c => c == third), Is.SameAs(third));
            Assert.That(WGGuideLayoutSystem.FirstUsable(candidates, _ => false), Is.Null);
        });
    }

    [Test]
    public async Task ErrorSpriteIsNotUsable()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var layouts = client.System<WGGuideLayoutSystem>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            // An entity with no sprite draws as the engine's error sprite.
            var unseen = prototypes.EnumeratePrototypes<EntityPrototype>()
                .FirstOrDefault(p => !p.Abstract && !p.Components.ContainsKey("Sprite") && !p.Components.ContainsKey("Icon"));

            var section = prototypes.Index<GuideEntryPrototype>("WGGuideSectionCharacter");

            Assert.Multiple(() =>
            {
                Assert.That(unseen, Is.Not.Null, "no entity without a sprite to test with.");
                if (unseen != null)
                    Assert.That(layouts.IsUsable(new SpriteSpecifier.EntityPrototype(unseen.ID)), Is.False);

                Assert.That(layouts.IsUsable(WGFontAwesome.Sprite("gear")), Is.True);
                Assert.That(layouts.Candidates(section).First(), Is.SameAs(section.Icon), "an entry's own icon isn't tried first.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NamesAndSectionPagesResolve()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var pages = client.System<WGGuidebookPages>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var loc = client.ResolveDependency<ILocalizationManager>();

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                // A name with no spaces and a hyphen is a Fluent key; plain English names stay as written.
                foreach (var entry in prototypes.EnumeratePrototypes<GuideEntryPrototype>().Where(e => !lore.IsLore(e.ID)))
                {
                    if (entry.Name.Contains(' ') || !entry.Name.Contains('-'))
                        continue;

                    Assert.That(loc.HasString(entry.Name), $"{entry.ID} is named {entry.Name}, which no locale file defines.");
                }

                foreach (var entry in prototypes.EnumeratePrototypes<GuideEntryPrototype>().Where(e => e.ID.StartsWith("WGGuideSection")))
                {
                    var page = pages.Get(entry);
                    Assert.That(page.Missing, Is.False, $"{entry.ID} has no page at {entry.Text}.");
                    Assert.That(entry.Icon, Is.Not.Null, $"{entry.ID} has no icon.");
                    foreach (var target in page.LinkTargets)
                    {
                        Assert.That(prototypes.HasIndex<GuideEntryPrototype>(target), $"{entry.ID} links to {target}, which is no guide entry.");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
