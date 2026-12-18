#nullable enable
using System.Linq;
using Content.Shared._WG.ChatFormatting;
using NUnit.Framework;
using Robust.Shared.Utility;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Gradients and effects on paper land on their words, and everything paper already reads is left alone.</summary>
[TestFixture]
[TestOf(typeof(WGPaperStyle))]
public sealed class WGChatPaperStyleTest
{
    private const int Letters = 300;

    /// <summary>The page as drawn: its text, and a letter for each character of how it is styled.</summary>
    private static (string Text, string Styles) Draw(string typed, int letters = Letters, bool enabled = true)
    {
        var message = new FormattedMessage();
        message.AddMarkupPermissive(WGPaperStyle.Markup(typed, letters, enabled));
        var text = string.Empty;
        var shown = string.Empty;
        var styles = System.Array.Empty<WGCharStyle>();
        var at = 0;
        foreach (var node in message.Nodes)
        {
            if (node.Name == WGChatStyleWire.TagName)
            {
                styles = node.Closing ? System.Array.Empty<WGCharStyle>() : WGChatStyleWire.Decode(node.Value.StringValue!);
                at = 0;
            }

            if (node.Name != null)
                continue;

            foreach (var character in node.Value.StringValue!)
            {
                var style = at < styles.Length ? styles[at] : default;
                at++;
                text += character.ToString();
                shown += (style.HasColor ? "c" : style.Rainbow ? "r" : style.Moves ? "m" : ".");
            }
        }

        return (text, shown);
    }

    /// <summary>A page with none of the new tags is drawn from the very text that was typed.</summary>
    [Test]
    [TestCase("Dear crew, [bold]stop[/bold].")]
    [TestCase("[head=1]Menu[/head]\n[bullet/]soup [color=red]hot[/color]")]
    [TestCase("a [ b ] c [1] \\[gradient=red,blue]")]
    [TestCase("[color=#ff0000][italic]x[/color]")]
    public void OtherPagesAreLeftAlone(string typed)
    {
        Assert.That(WGPaperStyle.Markup(typed, Letters), Is.EqualTo(typed));
    }

    [Test]
    [TestCase("a [gradient=red,blue]bcd[/gradient] e", "a bcd e", "..ccc..")]
    [TestCase("[rainbow]ab[/rainbow][shake]cd[/shake]", "abcd", "rrmm")]
    [TestCase("[wave]a[bold]b[/bold]c[/wave]", "abc", "mmm")]
    [TestCase("[bold]a[wave]b[/bold]c[/wave]d", "abcd", ".mm.")]
    [TestCase("[gradient=red,blue]a", "a", "c")]
    public void StylesLandOnTheirWords(string typed, string text, string styles)
    {
        Assert.That(Draw(typed), Is.EqualTo((text, styles)), WGPaperStyle.Markup(typed, Letters));
    }

    /// <summary>Paper's own color tag keeps its place: it wins inside a gradient, and gives way to one inside it.</summary>
    [Test]
    [TestCase("[gradient=red,blue]a[color=green]b[/color]c[/gradient]", "c.c")]
    [TestCase("[color=green]a[gradient=red,blue]b[/gradient]c[/color]", ".c.")]
    [TestCase("[shake]a[color=green]b[/color][/shake]", "mm")]
    public void TheInnermostColorWins(string typed, string styles)
    {
        var markup = WGPaperStyle.Markup(typed, Letters);
        Assert.Multiple(() =>
        {
            Assert.That(Draw(typed).Styles, Is.EqualTo(styles), markup);
            Assert.That(markup, Does.Contain("[color=green]").And.Contain("[/color]"), "Paper draws this tag itself.");
        });
    }

    /// <summary>A gradient runs over the words alone, whatever tags are between them.</summary>
    [Test]
    public void AGradientSkipsTheTagsInIt()
    {
        const string typed = "[gradient=#000000,#ffffff]a[bold]b[/bold]c[/gradient]";
        var colors = FormattedMessage.FromMarkupOrThrow(WGPaperStyle.Markup(typed, Letters)).Nodes
            .Where(node => node.Name == WGChatStyleWire.TagName && !node.Closing)
            .SelectMany(node => WGChatStyleWire.Decode(node.Value.StringValue!))
            .Select(style => style.Color);
        Assert.That(colors, Is.EqualTo(new[] { 0x000000, 0x808080, 0xFFFFFF }));
    }

    /// <summary>Escapes take one character on the page, and an escaped tag is text.</summary>
    [Test]
    [TestCase(@"[wave]a\[b\]c[/wave]d", "a[b]cd", "mmmmm.")]
    [TestCase(@"[wave]a\\b[/wave]", @"a\b", "mmm")]
    [TestCase(@"\[wave]a [shake]b[/shake]", "[wave]a b", "........m")]
    [TestCase("[wave]1 [ 2[/wave]", "1 [ 2", "mmmmm")]
    public void EscapesAndBracketsCountAsDrawn(string typed, string text, string styles)
    {
        Assert.That(Draw(typed), Is.EqualTo((text, styles)), WGPaperStyle.Markup(typed, Letters));
    }

    /// <summary>The tag the styles are drawn with can't be typed, so it can't get round the limits.</summary>
    [Test]
    [TestCase("[wgstyle=\"900s\"]a[/wgstyle]")]
    [TestCase("[ wgstyle = \"900s\" ]a[/ wgstyle ]")]
    [TestCase("[wgstyle=\"900s\" paper=1/]a")]
    public void TheDrawingTagCantBeTyped(string typed)
    {
        Assert.That(Draw(typed), Is.EqualTo((typed, new string('.', typed.Length))));
    }

    /// <summary>Text on either side of a style tag doesn't join into a tag when that one comes off.</summary>
    [Test]
    [TestCase("[wg[wave][/wave]style=\"900s\"]abc[/wg[wave][/wave]style]", "[wgstyle=\"900s\"]abc[/wgstyle]")]
    [TestCase("[bo[wave][/wave]ld]a", "[bold]a")]
    [TestCase("\\[wave][/wave]\\", "[wave]\\")]
    public void TextCantJoinIntoATag(string typed, string text)
    {
        var expected = (text, new string('.', text.Length));
        Assert.Multiple(() =>
        {
            Assert.That(Draw(typed), Is.EqualTo(expected));
            Assert.That(Draw(typed, letters: 0), Is.EqualTo(expected));
            Assert.That(Draw(typed, enabled: false), Is.EqualTo(expected));
        });
    }

    /// <summary>A tag the rich text parser can't read shows as text, so it is styled with the words around it.</summary>
    [Test]
    [TestCase("[wave]a[foo=!]b[/wave]", "a[foo=!]b")]
    [TestCase("[wave]a[ /color]b[/wave]", "a[ /color]b")]
    public void TagsThatCantBeReadCountAsText(string typed, string text)
    {
        Assert.That(Draw(typed), Is.EqualTo((text, new string('m', text.Length))), WGPaperStyle.Markup(typed, Letters));
    }

    /// <summary>A long unfinished tag is read in one pass; trying it again from every letter took seconds at this length.</summary>
    [Test]
    [TestCase('a')]
    [TestCase(' ')]
    public void UnfinishedTagsAreQuick(char filler)
    {
        var typed = "[" + new string(filler, 50_000) + "[wave]b[/wave]";
        var watch = System.Diagnostics.Stopwatch.StartNew();
        WGPaperStyle.Markup(typed, Letters);
        Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(1));
    }

    /// <summary>The server's limits hold: only so many letters move, and with styling off the tags only come off.</summary>
    [Test]
    public void TheLimitsHold()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Draw("[shake]ab[bold]cd[/bold][/shake]", letters: 3), Is.EqualTo(("abcd", "mmm.")));
            Assert.That(Draw("[shake]ab[/shake] [gradient=red,blue]c[/gradient]", enabled: false), Is.EqualTo(("ab c", "....")));
        });
    }
}
