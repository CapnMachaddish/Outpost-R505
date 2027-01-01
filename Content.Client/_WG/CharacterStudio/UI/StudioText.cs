using System.Numerics;
using Content.Client._WG.Humanoid;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>A line of text that asks for no width, and ends in an ellipsis where it gets less than it needs.</summary>
public sealed class StudioText : Label
{
    private const string Ellipsis = "…";

    private readonly bool _tells;
    private string _whole = string.Empty;
    private float _fitted = -1;

    /// <param name="tells">Whether it says all of it when pointed at while it is cut. Not for one in a control with a tooltip of its own.</param>
    public StudioText(bool tells = false)
    {
        ClipText = true;
        _tells = tells;
        if (tells)
            MouseFilter = MouseFilterMode.Pass;
    }

    /// <summary>All of what it says, whatever fits.</summary>
    public new string Text
    {
        get => _whole;
        set
        {
            if (value == _whole)
                return;

            _whole = value;
            _fitted = -1;
            base.Text = value;
            InvalidateArrange();
            // It asks for no width, so what it is in wouldn't know that it could use another.
            Parent?.InvalidateArrange();
        }
    }

    /// <summary>What there is room for.</summary>
    public string Shown => base.Text ?? string.Empty;

    /// <summary>The width that it takes to show all of it.</summary>
    public float WholeWidth => WolfgateTileCaption.TextWidth(Font, _whole, UIScale);

    private Font Font => FontOverride ?? (TryGetStyleProperty<Font>(StylePropertyFont, out var font) ? font : UserInterfaceManager.ThemeDefaults.LabelFont);

    // Only here, as a scroll container can measure at a wider width without arranging again.
    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        Fit(finalSize.X);
        return base.ArrangeOverride(finalSize);
    }

    protected override void StylePropertiesChanged()
    {
        _fitted = -1;
        InvalidateArrange();
        base.StylePropertiesChanged();
    }

    protected override void UIScaleChanged()
    {
        _fitted = -1;
        InvalidateArrange();
        base.UIScaleChanged();
    }

    private void Fit(float width)
    {
        if (width <= 0 || width == _fitted)
            return;

        _fitted = width;
        var shown = Shorten(_whole, Font, width, UIScale);
        if (base.Text != shown)
            base.Text = shown;

        if (_tells)
            ToolTip = shown == _whole ? null : _whole;
    }

    /// <summary>As much of a text as fits a width, with an ellipsis if that isn't all.</summary>
    public static string Shorten(string text, Font font, float width, float scale)
    {
        // Widths are rounded on the way here.
        if (text.Length == 0 || Measured(text) <= width + 0.5f)
            return text;

        return text.Substring(0, WolfgateTileCaption.FitLength(text, width, Measured, Ellipsis)).TrimEnd() + Ellipsis;

        float Measured(string part) => WolfgateTileCaption.TextWidth(font, part, scale);
    }
}
