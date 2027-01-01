using System.Collections.Generic;
using Content.Shared._WG.Guidebook.Markdown;
using NUnit.Framework;
using Robust.Shared.Utility;

namespace Content.Tests._WG.Guidebook;

[TestFixture]
[TestOf(typeof(WGGuideMarkdown))]
public sealed class WGGuideMarkdownTest
{
    private static IEnumerable<TestCaseData> Vectors()
    {
        foreach (var (name, markdown, document) in WGGuideMarkdownVectors.All)
        {
            yield return new TestCaseData(markdown, document).SetName($"ToDocument_{name}");
        }
    }

    [TestCaseSource(nameof(Vectors))]
    public void ToDocumentMatchesTheReference(string markdown, string document)
    {
        Assert.That(WGGuideMarkdown.ToDocument(markdown), Is.EqualTo(document));
    }

    [Test]
    public void VectorsCoverTheFormat()
    {
        Assert.That(WGGuideMarkdownVectors.All, Has.Length.GreaterThanOrEqualTo(60));
    }

    [Test]
    public void ExtensionDecidesTheFormat()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideMarkdown.IsMarkdownPath(new ResPath("/ServerInfo/_WG/Guidebook/Glossary.md")), Is.True);
            Assert.That(WGGuideMarkdown.IsMarkdownPath(new ResPath("/Uploaded/guidebook/WGGlossary.MD")), Is.True);
            Assert.That(WGGuideMarkdown.IsMarkdownPath(new ResPath("/ServerInfo/Guidebook/Survival.xml")), Is.False);
            Assert.That(WGGuideMarkdown.IsMarkdownPath(new ResPath("/ServerInfo/Guidebook/md")), Is.False);
        });
    }

    [Test]
    public void PageSourceLeavesXmlAlone()
    {
        const string text = "<Document>\n**not sugar in xml**\n</Document>\n";
        Assert.Multiple(() =>
        {
            Assert.That(WGGuidePageSource.ToMarkup(text, new ResPath("/A.xml")), Is.EqualTo(text));
            Assert.That(WGGuidePageSource.ToMarkup("**bold**\n", new ResPath("/A.md")),
                Is.EqualTo("<Document>\n[bold]bold[/bold]\n</Document>\n"));
        });
    }
}
