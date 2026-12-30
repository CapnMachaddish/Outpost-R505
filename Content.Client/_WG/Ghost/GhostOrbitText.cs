using System.Numerics;
using System.Text;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Ghost;

/// <summary>A line of text in the ghost menu that ends in an ellipsis when it doesn't fit.</summary>
public sealed class GhostOrbitText : Control
{
    private const string Ellipsis = "…";

    private string _text = string.Empty;
    private string _shown = string.Empty;
    private float _shownWidth;
    private bool _keepsEnd;
    private string? _instead;
    private (Font? Font, float Scale, int Width) _shownFor;

    public Font? FontOverride;
    public Color FontColorOverride = Color.White;

    /// <summary>Stands at the right end of its room.</summary>
    public bool Right;

    /// <summary>Asks for the width of its text. Otherwise it asks for none and takes what it is given.</summary>
    public bool Natural;

    /// <summary>What to show in place of a text that doesn't fit, rather than a part of it. Null for the part.</summary>
    public string? Instead
    {
        get => _instead;
        set
        {
            if (_instead == value)
                return;

            _instead = value;
            _shownFor = default;
        }
    }

    /// <summary>Gives up its middle and not its end when it doesn't fit, for names that differ only at the end.</summary>
    public bool KeepsEnd
    {
        get => _keepsEnd;
        set
        {
            if (_keepsEnd == value)
                return;

            _keepsEnd = value;
            _shownFor = default;
        }
    }

    /// <summary>Has a tooltip with all of the text while that is cut. A control in a button leaves the tooltip to the button.</summary>
    public bool TipWhenCut
    {
        init => MouseFilter = value ? MouseFilterMode.Pass : MouseFilterMode.Ignore;
    }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value)
                return;

            _text = value;
            _shownFor = default;

            // Nothing is drawn of an empty text, and so nothing would put its last tooltip away.
            if (value.Length == 0 && MouseFilter == MouseFilterMode.Pass)
                ToolTip = null;
            if (Natural)
                InvalidateMeasure();
        }
    }

    /// <summary>The width that all of the text takes.</summary>
    public float WholeWidth => TextWidth(_text, ActualFont()) / UIScale;

    public GhostOrbitText()
    {
        // Even the ellipsis can be wider than what room is left.
        RectClipContent = true;
        VerticalAlignment = VAlignment.Center;
    }

    /// <summary>
    /// As much of a text as fits a width, with an ellipsis for the rest: its beginning, or a little of that and as much of
    /// its end as there is room for.
    /// </summary>
    public static string Fit(string text, float width, Func<Rune, float> measure, bool keepsEnd = false)
    {
        var runes = new List<Rune>();
        var whole = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            runes.Add(rune);
            whole += measure(rune);
        }

        if (whole <= width)
            return text;

        var room = width - measure(new Rune(Ellipsis[0]));
        var head = Take(runes, keepsEnd ? room / 3f : room, measure, out var used);
        if (!keepsEnd)
            return string.Concat(head.TrimEnd(), Ellipsis);

        var first = runes.Count;
        for (var left = room - used; first > 0; first--)
        {
            left -= measure(runes[first - 1]);
            if (left < 0f)
                break;
        }

        var tail = Take(runes.GetRange(first, runes.Count - first), room, measure, out _);
        return string.Concat(head.TrimEnd(), Ellipsis, tail.TrimStart());
    }

    /// <summary>The characters from the start that fit a width.</summary>
    private static string Take(List<Rune> runes, float width, Func<Rune, float> measure, out float used)
    {
        used = 0f;
        var taken = new StringBuilder();
        foreach (var rune in runes)
        {
            var next = measure(rune);
            if (used + next > width)
                break;

            used += next;
            taken.Append(rune.ToString());
        }

        return taken.ToString();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var font = ActualFont();
        var height = font.GetHeight(UIScale) / UIScale;

        // A pixel more, or rounding could cut a text that has just enough room.
        return new Vector2(Natural && _text.Length > 0 ? (TextWidth(_text, font) + 1f) / UIScale : 0f, height);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_text.Length == 0)
            return;

        var font = ActualFont();
        var wanted = (font, UIScale, PixelSize.X);
        if (_shownFor != wanted)
        {
            _shownFor = wanted;
            _shown = Fit(_text, PixelSize.X, rune => TextWidth(rune, font), _keepsEnd);
            if (_shown != _text && _instead != null)
                _shown = Fit(_instead, PixelSize.X, rune => TextWidth(rune, font));
            _shownWidth = TextWidth(_shown, font);
            if (MouseFilter == MouseFilterMode.Pass)
                ToolTip = _shown == _text ? null : _text;
        }

        var left = Right ? MathF.Max(0f, PixelSize.X - _shownWidth) : 0f;
        handle.DrawString(font, new Vector2(left, (PixelSize.Y - font.GetHeight(UIScale)) / 2f), _shown, UIScale, FontColorOverride);
    }

    private float TextWidth(string text, Font font)
    {
        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            width += TextWidth(rune, font);
        }

        return width;
    }

    private float TextWidth(Rune rune, Font font) => font.GetCharMetrics(rune, UIScale)?.Advance ?? 0f;

    private Font ActualFont()
    {
        if (FontOverride is { } font)
            return font;

        return TryGetStyleProperty<Font>(Label.StylePropertyFont, out var styled) ? styled : UserInterfaceManager.ThemeDefaults.LabelFont;
    }
}

/// <summary>
/// A name with its marks right behind it. The first child gives way when there isn't room for all of them, so a mark is never
/// pushed out or into what comes next.
/// </summary>
public sealed class GhostOrbitNameLine : Control
{
    private const float Gap = 5;

    /// <summary>The width that all of it takes, as last measured.</summary>
    public float NaturalWidth { get; private set; }

    public GhostOrbitNameLine()
    {
        HorizontalExpand = true;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var height = 0f;
        var width = 0f;
        foreach (var child in Children)
        {
            child.Measure(availableSize);
            if (!child.Visible)
                continue;

            height = MathF.Max(height, child.DesiredSize.Y);
            width += child.DesiredSize.X + Gap;
        }

        // The line it stands in shares its room by this width, and hears nothing of it since this asks for none.
        width = MathF.Max(0f, width - Gap);
        if (MathF.Abs(width - NaturalWidth) > 0.01f)
            Parent?.InvalidateArrange();

        NaturalWidth = width;
        return new Vector2(0f, height);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var marks = 0f;
        for (var i = 1; i < ChildCount; i++)
        {
            var mark = GetChild(i);
            if (mark.Visible)
                marks += mark.DesiredSize.X + Gap;
        }

        var left = 0f;
        for (var i = 0; i < ChildCount; i++)
        {
            var child = GetChild(i);
            if (!child.Visible)
                continue;

            var width = i == 0 ? MathF.Min(child.DesiredSize.X, MathF.Max(0f, finalSize.X - marks)) : child.DesiredSize.X;
            child.Arrange(UIBox2.FromDimensions(new Vector2(left, 0f), new Vector2(width, finalSize.Y)));
            left += width + Gap;
        }

        return finalSize;
    }
}
