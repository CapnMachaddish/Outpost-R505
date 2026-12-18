using System;
using System.Linq;
using Content.Shared._WG.ChatFormatting;
using NUnit.Framework;
using Robust.Shared.Utility;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Styled words go out as one tag that holds them whole, and come back with the colours they had.</summary>
[TestFixture]
[TestOf(typeof(WGChatStyleWire))]
public sealed class WGChatStyleWireTest
{
    private static string Safe(string typed, bool italic = false)
    {
        return WGChatEmphasis.Safe(WGChatStyle.Parse(typed), italic);
    }

    [Test]
    [TestCase("a [color=red]b c[/color] d", "[wgstyle=\"2,3:ff0000,2\"]a b c d[/wgstyle]", "one colour")]
    [TestCase("[color=red]l[/color][color=red]a[/color]", "[wgstyle=\"2:ff0000\"]la[/wgstyle]", "neighbours join")]
    [TestCase("[color=red]a +b+[/color]", "[wgstyle=\"2:ff0000\"]a [/wgstyle][bold][wgstyle=\"1:ff0000\"]b[/wgstyle][/bold]", "emphasis goes outside")]
    [TestCase("+a+ [color=red]b[/color]", "[bold]a[/bold][wgstyle=\"1,1:ff0000\"] b[/wgstyle]", "unstyled emphasis has no tag")]
    [TestCase("[color=red][x[/color]", "[wgstyle=\"2:ff0000\"]\\[x[/wgstyle]", "the words are still escaped")]
    [TestCase("[rainbow][wave]a[/wave]b[/rainbow][shake]c[/shake]", "[wgstyle=\"1rw,1r,1s\"]abc[/wgstyle]", "effects are letters")]
    [TestCase("[scramble][gradient=#000000,#020202]abc", "[wgstyle=\"3x:000000:020202\"]abc[/wgstyle]", "a blend and a motion")]
    [TestCase("plain", "plain", "nothing styled")]
    public void StyledWordsAreWrittenAsOneTag(string typed, string expected, string reason)
    {
        Assert.That(Safe(typed), Is.EqualTo(expected), reason);
    }

    [Test]
    public void ColorsComeBackAsTheyWere()
    {
        var random = new Random(20261215);
        var parsed = WGChatStyle.Parse("[gradient=#ff0000,#ffff00,#00ff88,#2200ff]" + new string('x', 700) + "[/gradient]").Styles!;
        var mixed = Enumerable.Range(0, 400).Select(_ => random.Next(4) switch
        {
            0 => default,
            1 => default(WGCharStyle).WithRainbow().WithMotion(WGMotion.Wave),
            _ => WGCharStyle.Colored(random.Next(0x1000000)).WithMotion((WGMotion) random.Next(4)),
        }).ToArray();
        foreach (var styles in new[] { parsed, mixed, parsed.Concat(mixed).Concat(parsed).ToArray() })
        {
            var back = WGChatStyleWire.Decode(WGChatStyleWire.Encode(styles));
            Assert.That(back, Has.Length.EqualTo(styles.Length));
            for (var i = 0; i < styles.Length; i++)
            {
                Assert.That(back[i].HasColor, Is.EqualTo(styles[i].HasColor), $"Character {i}");
                Assert.That(back[i].Rainbow, Is.EqualTo(styles[i].Rainbow), $"Character {i}");
                Assert.That(back[i].Motion, Is.EqualTo(styles[i].Motion), $"Character {i}");
                for (var shift = 0; shift <= 16; shift += 8)
                {
                    Assert.That(Math.Abs((back[i].Color >> shift & 0xFF) - (styles[i].Color >> shift & 0xFF)), Is.LessThanOrEqualTo(1), $"Character {i}");
                }
            }
        }
    }

    [Test]
    public void ALongGradientStaysSmall()
    {
        var sent = Safe("[gradient=red,yellow,blue]" + new string('x', 4900) + "[/gradient]");
        Assert.That(sent, Has.Length.LessThan(4900 * 2));
    }

    [Test]
    [TestCase("")]
    [TestCase("x")]
    [TestCase("-5:ff0000")]
    [TestCase("3:nothex")]
    [TestCase("3z:ff0000")]
    [TestCase("2147483647:ff0000")]
    [TestCase("3:ff0000:0000ff:00ff00")]
    public void UnreadableRunsColorNothing(string runs)
    {
        Assert.That(WGChatStyleWire.Decode(runs), Is.Empty);
    }

    [Test]
    [TestCase("[color=red]+loud+ |soft| ^small^[/color] [x] \\", false)]
    [TestCase("+a [color=red]|b+ c|[/color] ^d", true)]
    [TestCase("~~[color=#123]~+ ~~ +~[/color]~~|~", false)]
    public void TheMarkupAlwaysParsesToTheWords(string typed, bool italic)
    {
        var words = WGChatEmphasis.Safe(WGChatStyle.Parse(typed).Text, italic);
        var expected = FormattedMessage.FromMarkupOrThrow(words).ToString();
        var styled = Safe(typed, italic);
        Assert.Multiple(() =>
        {
            Assert.That(FormattedMessage.FromMarkupOrThrow(styled).ToString(), Is.EqualTo(expected));
            Assert.That(FormattedMessage.FromMarkupOrThrow(WGChatStyleWire.Strip(styled)).ToString(), Is.EqualTo(expected));
            Assert.That(WGChatStyleWire.Strip(styled), Does.Not.Contain(WGChatStyleWire.TagName));
        });
    }

    /// <summary>A voice colour on the radio is sent marked, and only where nothing was typed.</summary>
    [Test]
    public void RadioVoiceColorsAreMarked()
    {
        var words = WGChatStyle.Underlay(WGChatStyle.Parse("[color=red]ab[/color][shake]cd[/shake]ef"), new[] { 0x0000FF, 0x00FF00 }, radioVoice: true);
        var back = WGChatStyleWire.Decode(WGChatStyleWire.Encode(words.Styles!));
        Assert.Multiple(() =>
        {
            Assert.That(back.Select(style => style.RadioVoice), Is.EqualTo(new[] { false, false, true, true, true, true }));
            Assert.That(back.Select(style => style.Motion == WGMotion.Shake), Is.EqualTo(new[] { false, false, true, true, false, false }));
            Assert.That(back[0].Color, Is.EqualTo(0xFF0000));
            Assert.That(back[5].Color, Is.EqualTo(0x00FF00));
        });
    }

    [Test]
    public void StrippingLeavesATypedTagAlone()
    {
        const string typed = "\\[wgstyle=\"1\"]x\\[/wgstyle]";
        Assert.That(WGChatStyleWire.Strip(typed), Is.EqualTo(typed));
    }

    [Test]
    public void LaterLinesOfAStyledMessageAreIndented()
    {
        var styled = FormattedMessage.FromMarkupOrThrow(Safe("waves\n[color=red]fake[/color]", italic: true)).ToString();
        var plain = FormattedMessage.FromMarkupOrThrow(Safe("waves\nfine", italic: true)).ToString();
        Assert.Multiple(() =>
        {
            Assert.That(styled, Is.EqualTo($"waves\n{WGChatEmphasis.LineIndent}fake"));
            Assert.That(plain, Is.EqualTo("waves\nfine"));
        });
    }

    [Test]
    [TestCase(0x000000)]
    [TestCase(0x0000FF)]
    [TestCase(0x8F4A4B)]
    [TestCase(0xFFFF00)]
    public void DarkColorsAreBrightenedUntilReadable(int color)
    {
        const int background = 0x2B2B2B;
        var shown = WGChatContrast.Brighten(color, background);
        Assert.Multiple(() =>
        {
            Assert.That(WGChatContrast.Ratio(shown, background), Is.GreaterThanOrEqualTo(WGChatContrast.Readable - 0.05f));
            if (WGChatContrast.Ratio(color, background) >= WGChatContrast.Readable)
                Assert.That(shown, Is.EqualTo(color), "A readable colour is left alone.");
        });
    }

    /// <summary>At the default setting a dark colour is turned up in its own hue, with no white in it.</summary>
    [Test]
    public void ADarkRedStaysRed()
    {
        var shown = WGChatContrast.Brighten(0x8B0000, 0x2B2B2B, WGChatContrast.RatioFor(WGChatStyleCVars.Brightness.DefaultValue));
        Assert.Multiple(() =>
        {
            Assert.That(shown >> 16, Is.InRange(0x8C, 0xFF));
            Assert.That(shown & 0xFFFF, Is.Zero, $"{shown:x6} has turned pink.");
        });
    }

    /// <summary>The setting runs from colours as picked to the strongest contrast, and more of it is never darker.</summary>
    [Test]
    public void BrightnessIsTheReadersChoice()
    {
        const int background = 0x2B2B2B;
        var ratios = Enumerable.Range(0, 11)
            .Select(step => WGChatContrast.Ratio(WGChatContrast.Brighten(0x200010, background, WGChatContrast.RatioFor(step / 10f)), background))
            .ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(WGChatContrast.Brighten(0x200010, background, WGChatContrast.RatioFor(0f)), Is.EqualTo(0x200010));
            Assert.That(ratios.Skip(1), Is.Ordered.Ascending);
            Assert.That(ratios[^1], Is.EqualTo(WGChatContrast.Strongest).Within(0.1f));
        });
    }
}
