using System;
using System.Globalization;
using System.Linq;
using Content.Shared._WG.ChatFormatting;
using Content.Shared._WG.ChatInput;
using Content.Shared._WG.EmoteSpeech;
using NUnit.Framework;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Edge cases of the style buttons, the parser and palettes that review turned up.</summary>
[TestFixture]
[TestOf(typeof(WGChatStyleEdit))]
public sealed class WGChatStyleEditFixTest
{
    private static string Show(WGChatFormatResult result)
    {
        return result.Text.Insert(result.SelectionEnd, "}").Insert(result.SelectionStart, "{");
    }

    /// <summary>Two separate colours selected together are recoloured as one, not taken for a single pair.</summary>
    [Test]
    public void TwoPairsAreNotOne()
    {
        const string text = "[color=red]a[/color] [color=blue]b[/color]";
        var result = WGChatStyleEdit.Toggle(text, 11, text.Length - 8, WGChatStyle.ColorTag, "green");
        var shown = WGChatStyle.Parse(result.Text);
        Assert.Multiple(() =>
        {
            Assert.That(shown.Text, Is.EqualTo("a b"), result.Text);
            Assert.That(shown.Styles, Is.All.EqualTo(WGCharStyle.Colored(0x008000)), result.Text);
            Assert.That(Show(result), Does.Contain("{a b}"));
        });
    }

    /// <summary>A tag a backslash escapes stays text when the colour around it comes off.</summary>
    [Test]
    public void AnEscapedTagIsText()
    {
        const string text = @"\[color=red]hi[/color]";
        var result = WGChatStyleEdit.Remove(text, 12, 14, colors: true);
        Assert.That(result.Text, Does.StartWith(@"\[color=red]hi"), "The escaped tag and the text after it stay.");
    }

    /// <summary>A backslash next to the selection doesn't escape the tags put around it, and stays in the message.</summary>
    [Test]
    [TestCase(@"\abc", 1, 4)]
    [TestCase(@"abc\", 0, 4)]
    [TestCase(@"abc\ d", 0, 5)]
    [TestCase(@"\\abc", 2, 5)]
    [TestCase(@"a\b", 1, 2)]
    public void ABackslashDoesntEscapeTheNewTags(string text, int start, int end)
    {
        var result = WGChatStyleEdit.Toggle(text, start, end, WGChatStyle.ColorTag, "red");
        Assert.That(WGChatStyle.Parse(result.Text).Text, Is.EqualTo(text), result.Text);
    }

    /// <summary>Taking a colour off part of a stretch leaves it on the rest, whatever else is open.</summary>
    [Test]
    public void TheRestOfAStretchKeepsItsColor()
    {
        const string text = "[color=red]one [wave]two three[/color] four[/wave]";
        var start = text.IndexOf("two", StringComparison.Ordinal);
        var shown = WGChatStyle.Parse(WGChatStyleEdit.Remove(text, start, start + 3, colors: true).Text);
        Assert.Multiple(() =>
        {
            Assert.That(shown.Text, Is.EqualTo("one two three four"));
            Assert.That(shown.Styles!.Select(style => style.HasColor), Is.EqualTo("rrrr...rrrrrr.....".Select(c => c == 'r')));
            Assert.That(shown.Styles!.Select(style => style.Moves), Is.EqualTo("....wwwwwwwwwwwwww".Select(c => c == 'w')));
        });
    }

    /// <summary>Tags that cross still close by name, however many are open.</summary>
    [Test]
    public void ManyOpenTagsAreReadInOnePass()
    {
        var typed = string.Concat(Enumerable.Repeat("[wave]", 200000)) + "[color=red]a[/wave]b[/color]c" + string.Concat(Enumerable.Repeat("[/shake]", 200000));
        var read = WGChatStyle.Parse(typed);
        Assert.Multiple(() =>
        {
            Assert.That(read.Text, Is.EqualTo("abc"));
            Assert.That(read.Styles!.Select(style => style.HasColor), Is.EqualTo(new[] { true, true, false }));
            Assert.That(read.Styles!.All(style => style.Motion == WGMotion.Wave), Is.True);
        });
    }

    /// <summary>A name that comes again replaces the first, even when the list is full.</summary>
    [Test]
    public void ALaterPaletteReplacesTheFirstWhenFull()
    {
        var read = WGChatPalette.ReadAll("A: red\nB: red\nC: red\nA: blue", 2);
        Assert.Multiple(() =>
        {
            Assert.That(read.Select(palette => palette.Name), Is.EqualTo(new[] { "A", "B" }));
            Assert.That(read[0].Colors, Is.EqualTo(new[] { 0x0000FF }));
        });
    }

    /// <summary>A selection that ends inside a tag takes in the whole tag, so none is cut in two.</summary>
    [Test]
    public void ATagIsNeverCut()
    {
        const string text = "[color=red]a[/color]";
        var result = WGChatStyleEdit.Toggle(text, 11, 15, WGChatStyle.ColorTag, "green");
        Assert.That(WGChatStyle.Parse(result.Text).Text, Is.EqualTo("a"), result.Text);
    }

    /// <summary>A tag name with no value can be left unfinished and is still not OOC; an unknown name still is.</summary>
    [Test]
    [TestCase("[wave listen", true)]
    [TestCase("[rainbow", true)]
    [TestCase("[color me impressed", false)]
    [TestCase("[waves at you", false)]
    public void UnfinishedMotionTags(string typed, bool expected)
    {
        Assert.That(WGChatStyle.OpensLikeTag(typed), Is.EqualTo(expected));
    }

    /// <summary>Tags with spaces between them all count as the start of the message.</summary>
    [Test]
    public void SpacesBetweenLeadingTags()
    {
        Assert.That(WGChatStyle.LeadingTags("[shake] [wave]  hi"), Is.EqualTo(14));
    }

    /// <summary>With no motion allowed, nothing moves, spaces included.</summary>
    [Test]
    public void ZeroMotionStillsSpaces()
    {
        var limited = WGChatStyle.LimitMotion(WGChatStyle.Parse("[wave]a b"), 0);
        Assert.That(limited.Styles!.All(style => !style.Moves), Is.True);
    }

    /// <summary>Parts of one message share the motion budget.</summary>
    [Test]
    public void TheBudgetIsShared()
    {
        var budget = 3;
        var first = WGChatStyle.LimitMotion(WGChatStyle.Parse("[wave]ab"), ref budget);
        var second = WGChatStyle.LimitMotion(WGChatStyle.Parse("[wave]cd"), ref budget);
        Assert.Multiple(() =>
        {
            Assert.That(first.Styles![1].Moves, Is.True);
            Assert.That(second.Styles![0].Moves, Is.True);
            Assert.That(second.Styles[1].Moves, Is.False);
        });
    }

    /// <summary>Colour names read the same whatever the culture.</summary>
    [Test]
    public void NamesIgnoreTheCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.That(WGChatStyle.Parse("[color=WHITE]hi").Styles, Is.Not.Null);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>Each part of an emote says where it starts, so a quote inside speech is styled as itself.</summary>
    [Test]
    public void EmoteSegmentsKnowWhereTheyStart()
    {
        var segments = WGEmoteSpeechParser.Split("nods. ““hi”");
        Assert.Multiple(() =>
        {
            Assert.That(segments[1].Spoken, Is.True);
            Assert.That(segments[1].Text, Is.EqualTo("“hi"));
            Assert.That(segments[1].Start, Is.EqualTo(7));
        });
    }

    /// <summary>A long paste is read whole, so it can be merged with what is saved before the limit applies.</summary>
    [Test]
    public void PastesCanBeReadWhole()
    {
        var text = string.Join("\n", Enumerable.Range(0, 20).Select(i => $"P{i}: red"));
        Assert.That(WGChatPalette.ReadAll(text, int.MaxValue), Has.Count.EqualTo(20));
    }
}
