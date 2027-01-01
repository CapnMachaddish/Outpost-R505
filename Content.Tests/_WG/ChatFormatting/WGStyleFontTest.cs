using System.Collections.Generic;
using System.Linq;
using System.Text;
using Content.Client._WG.ChatFormatting;
using Content.Shared._WG.ChatFilters;
using Content.Shared._WG.ChatFormatting;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Typed colours are drawn on the right characters and leave the chat's own colours alone.</summary>
[TestFixture]
[TestOf(typeof(WGStyleFont))]
public sealed class WGStyleFontTest
{
    private static readonly Color Plain = Color.White;

    /// <summary>The colours of markup whose text is this colour.</summary>
    private static Stack<Color> Colors(Color plain)
    {
        return new Stack<Color>(new[] { plain });
    }

    [Test]
    public void EachCharacterTakesItsColor()
    {
        // The emoji is two characters, so the colour after it is the fourth.
        var words = WGChatStyle.Parse("a[color=#ff0000]\U0001F3B8[/color][color=#0000ff]b[/color]c");
        var font = new WGStyleFont(new DummyFont(), WGStyleTag.Read(WGChatStyleWire.Encode(words.Styles!)), Colors(Plain));
        var drawn = words.Text.EnumerateRunes().Select(rune => font.Next(rune, Plain).Color).ToArray();

        Assert.That(drawn, Is.EqualTo(new[] { Plain, Color.FromHex("#ff0000"), Color.FromHex("#0000ff"), Plain }));
    }

    [Test]
    public void AHighlightWinsAndAFadeIsKept()
    {
        var faded = Plain.WithAlpha(0.5f);
        var colors = Colors(faded);
        var font = new WGStyleFont(new DummyFont(), WGStyleTag.Read("9:ff0000"), colors);
        var rune = new Rune('x');
        var red = Color.FromHex("#ff0000").WithAlpha(0.5f);

        Assert.Multiple(() =>
        {
            Assert.That(font.Next(rune, faded).Color, Is.EqualTo(red));
            colors.Push(Color.Yellow);
            Assert.That(font.Next(rune, Color.Yellow).Color, Is.EqualTo(Color.Yellow), "A filter's highlight wins.");
            colors.Pop();
            colors.Push(faded);
            Assert.That(font.Next(rune, faded).Color, Is.EqualTo(faded), "A highlight in the line's own color wins too.");
            colors.Pop();
            Assert.That(font.Next(rune, faded).Color, Is.EqualTo(red), "The typed color comes back after the highlight.");
        });
    }

    /// <summary>A voice colour on the radio is only drawn for a listener who asked for them; a typed one always is.</summary>
    [Test]
    public void RadioVoiceColorsAreTheListenersChoice()
    {
        var red = Color.FromHex("#ff0000");
        var blue = Color.FromHex("#0000ff");
        Assert.Multiple(() =>
        {
            Assert.That(WGStyleTag.Read("1:ff0000,1v:0000ff").Colors, Is.EqualTo(new Color?[] { red, null }));
            Assert.That(WGStyleTag.Read("1:ff0000,1v:0000ff", radioVoice: true).Colors, Is.EqualTo(new Color?[] { red, blue }));
        });
    }

    [Test]
    public void LettersOnlyMoveWhenAskedTo()
    {
        var styles = WGStyleTag.Read("1w,1r,40x");
        var still = new WGStyleFont(new DummyFont(), styles, Colors(Plain));
        var moving = new WGStyleFont(new DummyFont(), styles, Colors(Plain), 1f);
        var later = new WGStyleFont(new DummyFont(), styles, Colors(Plain), 2f);
        var rune = new Rune('e');

        Assert.Multiple(() =>
        {
            Assert.That(still.Next(rune, Plain).Offset.Length(), Is.Zero);
            Assert.That(moving.Next(rune, Plain).Offset.Length(), Is.GreaterThan(0f));
            later.Next(rune, Plain);

            var fixedColor = still.Next(rune, Plain).Color;
            Assert.That(fixedColor, Is.Not.EqualTo(Plain), "A still rainbow has its colours.");
            Assert.That(moving.Next(rune, Plain).Color, Is.Not.EqualTo(later.Next(rune, Plain).Color), "A moving one drifts.");

            var scrambled = Enumerable.Range(0, 40).Count(_ => moving.Next(rune, Plain).Rune != rune);
            Assert.That(scrambled, Is.InRange(1, 20), "Some letters flicker and most can be read.");
            Assert.That(Enumerable.Range(0, 40).All(_ => still.Next(rune, Plain).Rune == rune));
        });
    }

    [Test]
    public void AFilterFindsAWordColoredLetterByLetter()
    {
        var markup = WGChatEmphasis.Safe(WGChatStyle.Parse("is that [color=red]A[/color][color=green]d[/color][color=blue]a[/color]?"));
        var lit = new WGChatFilterMatcher(new[] { "Ada" }).Highlight(markup, Color.Yellow);

        Assert.That(WGChatFilterMatcher.IsHit(FormattedMessage.FromMarkupOrThrow(lit)), Is.True);
    }
}
