using System;
using System.Linq;
using Content.Shared._WG.ChatFormatting;
using NUnit.Framework;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Typed style tags come off a message and become a colour for each character.</summary>
[TestFixture]
[TestOf(typeof(WGChatStyle))]
public sealed class WGChatStyleTest
{
    private static readonly WGCharStyle Red = WGCharStyle.Colored(0xFF0000);
    private static readonly WGCharStyle Blue = WGCharStyle.Colored(0x0000FF);
    private static readonly WGCharStyle None = default;

    /// <summary>Each way of writing a colour tag colours the words inside it.</summary>
    [Test]
    [TestCase("[color=red]hi[/color]", "hi", "a name")]
    [TestCase("[color=#ff0000]hi[/color]", "hi", "hex")]
    [TestCase("[color=#f00]hi[/color]", "hi", "short hex")]
    [TestCase("[COLOR = \"Red\" ]hi[/Color]", "hi", "case, spaces and quotes")]
    [TestCase("[color=#ff000000]hi[/color]", "hi", "opacity is dropped")]
    [TestCase("[color=red]hi", "hi", "left open")]
    public void ColorsTheWordsInside(string typed, string words, string reason)
    {
        var parsed = WGChatStyle.Parse(typed);
        Assert.Multiple(() =>
        {
            Assert.That(parsed.Text, Is.EqualTo(words), reason);
            Assert.That(parsed.Styles, Is.EqualTo(new[] { Red, Red }), reason);
        });
    }

    /// <summary>Tags that aren't style tags, or can't be read, stay in the words for the chat to escape.</summary>
    [Test]
    [TestCase("plain words")]
    [TestCase("[OOC chat")]
    [TestCase("[font size=40]big[/font]")]
    [TestCase("[color=notacolor]x")]
    [TestCase("[color]x")]
    [TestCase("[scramble rate=10 length=4]x")]
    [TestCase("[shake=3]x")]
    [TestCase("[gradient=red]x")]
    [TestCase("[gradient=red,red,red,red,red,red,red,red,red]x")]
    [TestCase("[wgstyle=\"1:ff0000\"]x[/wgstyle]")]
    [TestCase(@"\[color=red]x")]
    public void AnythingElseIsLeftInTheWords(string typed)
    {
        var parsed = WGChatStyle.Parse(typed);
        Assert.Multiple(() =>
        {
            Assert.That(parsed.Text, Is.EqualTo(typed));
            Assert.That(parsed.Styles, Is.Null);
        });
    }

    /// <summary>Under nested colours the innermost wins, and a stray close tag is dropped.</summary>
    [Test]
    public void TheInnermostTagWins()
    {
        var parsed = WGChatStyle.Parse("a[color=red]b[color=blue]c[/color]d[/color]e[/color]");
        Assert.Multiple(() =>
        {
            Assert.That(parsed.Text, Is.EqualTo("abcde"), "A close tag with nothing to close is dropped.");
            Assert.That(parsed.Styles, Is.EqualTo(new[] { None, Red, Blue, Red, None }));
        });
    }

    /// <summary>A gradient blends through its colours from the first letter to the last.</summary>
    [Test]
    public void AGradientRunsFromItsFirstColorToItsLast()
    {
        var parsed = WGChatStyle.Parse("[gradient=#000000,#ff0000,#0000ff]abcde[/gradient]");
        Assert.That(parsed.Styles, Is.EqualTo(new[]
        {
            WGCharStyle.Colored(0x000000), WGCharStyle.Colored(0x800000), Red, WGCharStyle.Colored(0x800080), Blue,
        }));
    }

    /// <summary>A colour and a motion apply to the same letters, the innermost of each kind winning.</summary>
    [Test]
    public void AColorAndAMotionApplyTogether()
    {
        var parsed = WGChatStyle.Parse("[wave][color=red]a[shake]b[/shake]c[/wave]d[/color][rainbow]e");
        Assert.Multiple(() =>
        {
            Assert.That(parsed.Text, Is.EqualTo("abcde"));
            Assert.That(parsed.Styles, Is.EqualTo(new[]
            {
                Red.WithMotion(WGMotion.Wave), Red.WithMotion(WGMotion.Shake), Red.WithMotion(WGMotion.Wave), Red, None.WithRainbow(),
            }));
        });
    }

    /// <summary>Past the motion limit letters keep their colour and stop moving; spaces don't count against it.</summary>
    [Test]
    public void OnlySoManyLettersMove()
    {
        var limited = WGChatStyle.LimitMotion(WGChatStyle.Parse("[shake][color=red]a b c[/color][/shake] [rainbow]de"), 2);
        Assert.Multiple(() =>
        {
            Assert.That(limited.Styles![0].Motion, Is.EqualTo(WGMotion.Shake));
            Assert.That(limited.Styles[1].Motion, Is.EqualTo(WGMotion.Shake), "A space moves with its words.");
            Assert.That(limited.Styles[2].Motion, Is.EqualTo(WGMotion.Shake), "A space doesn't count.");
            Assert.That(limited.Styles[3].Motion, Is.EqualTo(WGMotion.Shake));
            Assert.That(limited.Styles[4], Is.EqualTo(Red), "Past the limit the colour stays and the motion goes.");
            Assert.That(limited.Styles[^1].Moves, Is.False);
            Assert.That(limited.Styles[^1].HasColor, Is.True, "A still rainbow keeps its colours.");
        });
    }

    /// <summary>A voice colour fills letters typed without a colour and keeps their motion.</summary>
    [Test]
    public void AVoiceColorGoesUnderTypedOnes()
    {
        var words = WGChatStyle.Underlay(WGChatStyle.Parse("[shake]a[/shake][color=red]b[/color]c"), new[] { 0x0000FF });
        Assert.That(words.Styles, Is.EqualTo(new[] { Blue.WithMotion(WGMotion.Shake), Red, Blue }));
    }

    /// <summary>Tags around nothing leave neither words nor styling.</summary>
    [Test]
    public void TagsWithNoWordsLeaveNothing()
    {
        var parsed = WGChatStyle.Parse("[color=red][/color]");
        Assert.Multiple(() =>
        {
            Assert.That(parsed.Text, Is.Empty);
            Assert.That(parsed.Styles, Is.Null);
        });
    }

    /// <summary>The style tags at the start of a message are measured, and nothing else is.</summary>
    [Test]
    [TestCase("[color=red]hi", 11)]
    [TestCase("[color=red][gradient=red,blue]hi", 30)]
    [TestCase("[shake][wave]hi", 13)]
    [TestCase("[hi", 0)]
    [TestCase("hi [color=red]", 0)]
    [TestCase("", 0)]
    public void LeadingTagsAreMeasured(string typed, int expected)
    {
        Assert.That(WGChatStyle.LeadingTags(typed), Is.EqualTo(expected));
    }

    /// <summary>A colour tag cut off mid-way is still known as one, so its message isn't sent to OOC.</summary>
    [Test]
    [TestCase("[color=red hi", true)]
    [TestCase("[color=notacolor]hi", true)]
    [TestCase("[/gradient", false)]
    [TestCase("[/gradient]hi", true)]
    [TestCase("[color me impressed", false)]
    [TestCase("[hi", false)]
    [TestCase("hi", false)]
    public void AnUnfinishedTagIsStillSeenAsOne(string typed, bool expected)
    {
        Assert.That(WGChatStyle.OpensLikeTag(typed), Is.EqualTo(expected));
    }
}
