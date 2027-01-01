using Content.Shared._WG.ChatFilters;
using NUnit.Framework;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Tests._WG.ChatFilters;

/// <summary>Chat filter terms match whole words in any case, colour their hits in markup and mark the line.</summary>
[TestFixture]
[TestOf(typeof(WGChatFilterMatcher))]
public sealed class WGChatFilterMatcherTest
{
    [Test]
    [TestCase("Ada, over here", true, "at the start, before a comma")]
    [TestCase("is that ada?", true, "any capitals")]
    [TestCase("ADA!", true, "all capitals")]
    [TestCase("Adams is here", false, "inside a longer word")]
    [TestCase("armada", false, "at the end of a longer word")]
    [TestCase("Ada2 reporting", false, "a digit carries the word on")]
    [TestCase("it's Ada's turn", true, "before an apostrophe")]
    [TestCase("nothing to see", false, "not there")]
    [TestCase("", false, "empty")]
    public void MatchesWholeWords(string text, bool expected, string reason)
    {
        Assert.That(new WGChatFilterMatcher(new[] { "Ada" }).Matches(text), Is.EqualTo(expected), reason);
    }

    [Test]
    public void APhraseMatchesAsAWhole()
    {
        var matcher = new WGChatFilterMatcher(new[] { "Blue Sun" });

        Assert.Multiple(() =>
        {
            Assert.That(matcher.Matches("hail blue sun, this is the Ambition"), Is.True);
            Assert.That(matcher.Matches("a blue sunrise"), Is.False);
            Assert.That(matcher.Matches("the sun is blue"), Is.False);
        });
    }

    [Test]
    public void SymbolsInATermAreTakenAsTyped()
    {
        var matcher = new WGChatFilterMatcher(new[] { "C.C. (north)", "a+b" });

        Assert.Multiple(() =>
        {
            Assert.That(matcher.Matches("meet at C.C. (north) in five"), Is.True);
            Assert.That(matcher.Matches("meet at CxC. (north)"), Is.False, "A dot in a term isn't a wildcard.");
            Assert.That(matcher.Matches("so a+b then"), Is.True);
        });
    }

    [Test]
    public void TermsAreCleaned()
    {
        var terms = WGChatFilterMatcher.Clean(new[] { "  Ada ", "ada", "", "Ada Lovelace", new string('x', WGChatFilterMatcher.MaxTermLength + 1) });

        Assert.That(terms, Is.EqualTo(new[] { "Ada Lovelace", "Ada" }), "Trimmed, no doubles or overlong terms, longest first.");
    }

    [Test]
    public void NoTermsMatchNothing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGChatFilterMatcher.None.IsEmpty, Is.True);
            Assert.That(WGChatFilterMatcher.None.Matches("anything"), Is.False);
            Assert.That(WGChatFilterMatcher.None.Highlight("[bold]x[/bold]", Color.Red), Is.EqualTo("[bold]x[/bold]"));
            Assert.That(new WGChatFilterMatcher(new[] { " ", "" }).IsEmpty, Is.True);
        });
    }

    [Test]
    public void HighlightColoursTheWordsAndMarksTheLine()
    {
        var matcher = new WGChatFilterMatcher(new[] { "Ada", "Ada Lovelace" });
        var color = Color.FromHex("#17FFC1FF");
        const string line = "[bold]Bob[/bold] says, \"ada, is ADA Lovelace with Adams?\"";

        var marked = matcher.Highlight(line, color);

        Assert.Multiple(() =>
        {
            Assert.That(marked, Is.EqualTo(
                "[bold]Bob[/bold] says, \"[color=#17FFC1FF wgfilter=1]ada[/color], is [color=#17FFC1FF wgfilter=1]ADA Lovelace[/color] with Adams?\""));
            Assert.That(FormattedMessage.ValidMarkup(marked), Is.True, "The marked line has to parse.");
            Assert.That(WGChatFilterMatcher.IsHit(FormattedMessage.FromMarkupOrThrow(marked)), Is.True);
            Assert.That(WGChatFilterMatcher.IsHit(FormattedMessage.FromMarkupOrThrow(line)), Is.False);
            Assert.That(WGChatFilterMatcher.IsHit(FormattedMessage.FromMarkupOrThrow("[color=#17FFC1FF]ada[/color]")), Is.False,
                "A plain colour tag isn't a hit.");
        });
    }

    [Test]
    public void HighlightLeavesTagsAlone()
    {
        var matcher = new WGChatFilterMatcher(new[] { "red", "font" });
        const string line = "[color=red][font size=12]the red font[/font][/color]";

        var marked = matcher.Highlight(line, Color.White);

        Assert.Multiple(() =>
        {
            Assert.That(marked, Does.StartWith("[color=red][font size=12]the "), "A term inside a tag's brackets was taken for text.");
            Assert.That(marked, Does.EndWith("[/font][/color]"));
            Assert.That(FormattedMessage.ValidMarkup(marked), Is.True);
            Assert.That(FormattedMessage.RemoveMarkupOrThrow(marked), Is.EqualTo("the red font"));
        });
    }

    [Test]
    public void ATermWithABracketMatchesItsEscapedText()
    {
        var matcher = new WGChatFilterMatcher(new[] { "[CC]" });
        var line = FormattedMessage.EscapeText("report to [CC] now");

        var marked = matcher.Highlight(line, Color.White);

        Assert.Multiple(() =>
        {
            Assert.That(matcher.Matches("report to [CC] now"), Is.True);
            Assert.That(FormattedMessage.ValidMarkup(marked), Is.True);
            Assert.That(FormattedMessage.RemoveMarkupOrThrow(marked), Is.EqualTo("report to [CC] now"));
        });
    }
}
