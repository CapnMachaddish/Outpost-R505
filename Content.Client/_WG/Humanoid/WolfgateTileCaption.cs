using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Humanoid;

/// <summary>
/// A tile's name on two centred lines: it wraps between words, ends the second line with an ellipsis when that
/// overflows too, and always takes the height of two lines so tiles in a grid stay the same size.
/// </summary>
/// <remarks>It asks for no width, so a long name never widens its tile.</remarks>
public sealed class WolfgateTileCaption : Control
{
    private const string Ellipsis = "…";

    private readonly Label _first;
    private readonly Label _second;
    private readonly string _text;
    private float _wrappedWidth = -1;

    public WolfgateTileCaption(string text, string styleClass)
    {
        _text = text;
        _first = Line(styleClass);
        _second = Line(styleClass);
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Children = { _first, _second },
        });
        _first.Text = text;
        _second.Text = " ";
    }

    /// <summary>The first and second line as last wrapped.</summary>
    public (string First, string Second) Lines => (_first.Text ?? string.Empty, _second.Text ?? string.Empty);

    private static Label Line(string styleClass)
    {
        return new Label
        {
            ClipText = true,
            Align = Label.AlignMode.Center,
            HorizontalAlignment = HAlignment.Stretch,
            StyleClasses = { styleClass },
        };
    }

    // Two lines high whatever the text, so the measure never needs the wrap.
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        return new Vector2(0, size.Y);
    }

    // Wraps only here: a parent can measure again at a wider width, such as a scroll container at its whole width,
    // without arranging again, and a wrap in the measure would then stick.
    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        Wrap(finalSize.X);
        return base.ArrangeOverride(finalSize);
    }

    // New glyph metrics at the same width need a fresh wrap.
    protected override void StylePropertiesChanged()
    {
        _wrappedWidth = -1;
        InvalidateArrange();
        base.StylePropertiesChanged();
    }

    protected override void UIScaleChanged()
    {
        _wrappedWidth = -1;
        InvalidateArrange();
        base.UIScaleChanged();
    }

    /// <summary>Splits the name for a width in UI units; does nothing if that width is already done.</summary>
    public void Wrap(float width)
    {
        // Any shrink can clip a line that just fitted; a tiny growth can't unclip one.
        if (width <= 0 || width >= _wrappedWidth && width - _wrappedWidth < 0.5f)
            return;

        _wrappedWidth = width;
        var font = _first.TryGetStyleProperty<Font>(Label.StylePropertyFont, out var styled)
            ? styled
            : UserInterfaceManager.ThemeDefaults.DefaultFont;

        var (first, second) = Split(_text, width, s => TextWidth(font, s, UIScale));
        // A blank second line still holds its height.
        SetText(_first, first);
        SetText(_second, second.Length == 0 ? " " : second);
    }

    private static void SetText(Label label, string text)
    {
        if (label.Text != text)
            label.Text = text;
    }

    /// <summary>Splits <paramref name="text"/> into two lines no wider than <paramref name="width"/>.</summary>
    public static (string First, string Second) Split(string text, float width, Func<string, float> measure)
    {
        if (measure(text) <= width)
            return (text, string.Empty);

        var words = text.Split(' ');
        var taken = 0;
        for (var i = 1; i < words.Length; i++)
        {
            if (measure(string.Join(' ', words, 0, i)) > width)
                break;

            taken = i;
        }

        string first, rest;
        if (taken > 0)
        {
            first = string.Join(' ', words, 0, taken);
            rest = string.Join(' ', words, taken, words.Length - taken);
        }
        else
        {
            // The first word alone is too wide: break it where it overflows.
            var cut = FitLength(text, width, measure, string.Empty);
            first = text.Substring(0, cut);
            rest = text.Substring(cut).TrimStart();
        }

        if (measure(rest) <= width)
            return (first, rest);

        return (first, rest.Substring(0, FitLength(rest, width, measure, Ellipsis)).TrimEnd() + Ellipsis);
    }

    /// <summary>Longest prefix length of <paramref name="text"/> that fits with <paramref name="suffix"/>, at least one character.</summary>
    public static int FitLength(string text, float width, Func<string, float> measure, string suffix)
    {
        // The first whole character, even when it is a surrogate pair.
        var best = text.Length > 1 && char.IsHighSurrogate(text[0]) && char.IsLowSurrogate(text[1]) ? 2 : Math.Min(1, text.Length);
        for (var length = 1; length <= text.Length; length++)
        {
            // Never split a surrogate pair.
            if (length < text.Length && char.IsLowSurrogate(text[length]))
                continue;

            if (measure(text.Substring(0, length) + suffix) > width)
                break;

            best = length;
        }

        return best;
    }

    /// <summary>How wide a text is in UI units.</summary>
    public static float TextWidth(Font font, string text, float scale)
    {
        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            if (font.GetCharMetrics(rune, scale) is { } metrics)
                width += metrics.Advance;
        }

        return width / scale;
    }
}
