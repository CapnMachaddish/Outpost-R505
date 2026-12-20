#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Guidebook;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Controls;
using Content.Client.Guidebook.Richtext;
using Content.Shared._WG.Guidebook.Markdown;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>Markdown guide pages turn into markup the guidebook parses, and no page is left in the old format.</summary>
[TestFixture]
[TestOf(typeof(WGGuideMarkdown))]
public sealed class WGGuidebookMarkdownTest
{
    [Test]
    public async Task MarkdownPagesParse()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var resources = client.ResolveDependency<IResourceManager>();
        var parser = client.ResolveDependency<DocumentParsingManager>();
        var entries = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
            .Where(e => WGGuideMarkdown.IsMarkdownPath(e.Text))
            .ToList();

        Assert.That(entries, Is.Not.Empty, "no guide entry names a Markdown page.");
        foreach (var entry in entries)
        {
            await client.WaitAssertion(() =>
            {
                var markup = WGGuidePageSource.Read(resources, entry.Text);
                var document = new Document();
                Assert.That(parser.TryAddMarkup(document, markup), $"{entry.ID} ({entry.Text}) doesn't parse.");
                Assert.That(Errors(document), Is.Empty, $"{entry.ID} ({entry.Text}) has a guidebook error in it.");
                WGGuidePageControls.DeleteEmbeddedEntities(document, client.EntMan);
            });

            // Stay under the stylesheet update limit, as GuideEntryPrototypeTests does.
            await client.WaitRunTicks(1);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    [Ignore("enabled when the pages are converted")]
    public async Task NoXmlPagesRemain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        var prototypes = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            var xml = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
                .Where(e => !WGGuideMarkdown.IsMarkdownPath(e.Text))
                .Select(e => $"{e.ID}: {e.Text}")
                .OrderBy(line => line)
                .ToList();
            Assert.That(xml, Is.Empty,
                $"Guide pages still in the old format; run python Tools/_WG/Guidebook/pages_md.py --all:\n{string.Join("\n", xml)}");
        });

        await pair.CleanReturnAsync();
    }

    private static List<GuidebookError> Errors(Control control)
    {
        var found = new List<GuidebookError>();
        foreach (var child in control.Children)
        {
            if (child is GuidebookError error)
                found.Add(error);

            found.AddRange(Errors(child));
        }

        return found;
    }
}
