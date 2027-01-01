using System.Numerics;
using Content.Client._WG.Humanoid;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.AiCockpit;

/// <summary>One line of text from its first letter on, ending in an ellipsis where it doesn't fit. It asks for no width.</summary>
public sealed class WGAiFindLine : Control
{
    private const string Ellipsis = "…";

    private readonly Label _label;
    private readonly string _text;
    private float _fittedWidth = -1f;

    public WGAiFindLine(string text, string? styleClass = null)
    {
        _text = text;
        _label = new Label { Text = text, ClipText = true };
        if (styleClass != null)
            _label.AddStyleClass(styleClass);
        AddChild(_label);
    }

    // Fits only here, as a scroll container can measure at a wider width without arranging again.
    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        Fit(finalSize.X);
        return base.ArrangeOverride(finalSize);
    }

    protected override void StylePropertiesChanged()
    {
        _fittedWidth = -1f;
        InvalidateArrange();
        base.StylePropertiesChanged();
    }

    protected override void UIScaleChanged()
    {
        _fittedWidth = -1f;
        InvalidateArrange();
        base.UIScaleChanged();
    }

    private void Fit(float width)
    {
        if (width <= 0f || width == _fittedWidth)
            return;

        _fittedWidth = width;
        var font = _label.TryGetStyleProperty<Font>(Label.StylePropertyFont, out var styled)
            ? styled
            : UserInterfaceManager.ThemeDefaults.LabelFont;

        var shown = _text;
        if (Measured(_text) > width)
            shown = _text.Substring(0, WolfgateTileCaption.FitLength(_text, width, Measured, Ellipsis)).TrimEnd() + Ellipsis;

        if (_label.Text != shown)
            _label.Text = shown;
        return;

        float Measured(string text) => WolfgateTileCaption.TextWidth(font, text, UIScale);
    }
}
