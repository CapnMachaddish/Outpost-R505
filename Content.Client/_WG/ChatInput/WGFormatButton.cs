using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.ChatFormatting;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.ChatInput;

/// <summary>A composer toolbar button that shows an icon in place of a word; the icon dims while the button is disabled.</summary>
public sealed class WGFormatButton : ContainerButton
{
    private static readonly Color DisabledTint = Color.White.WithAlpha(0.35f);

    private readonly Control? _icon;

    public WGFormatButton(Control icon, string styleClass)
    {
        AddStyleClass(StyleClassButton);
        AddStyleClass(styleClass);
        icon.HorizontalAlignment = HAlignment.Center;
        icon.VerticalAlignment = VAlignment.Center;
        _icon = icon;
        AddChild(icon);
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();

        // The base constructor calls this before there is an icon.
        if (_icon != null)
            _icon.Modulate = Disabled ? DisabledTint : Color.White;
    }

    /// <summary>A big letter beside a small one, for small text.</summary>
    public static Control SmallIcon()
    {
        var big = WGFontAwesome.Label("font", 12);
        var small = WGFontAwesome.Label("font", 8);
        big.VerticalAlignment = VAlignment.Bottom;
        small.VerticalAlignment = VAlignment.Bottom;
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 1,
            Children = { big, small },
        };
    }

    /// <summary>A letter over a bar in the color that will be put on the text.</summary>
    public static Control ColorIcon(WGColorSwatch swatch)
    {
        var letter = WGFontAwesome.Label("font", 10);
        letter.HorizontalAlignment = HAlignment.Center;
        swatch.MinSize = new Vector2(14, 3);
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Children = { letter, swatch },
        };
    }
}

/// <summary>A block filled with one color, or with several blended from left to right.</summary>
public sealed class WGColorSwatch : Control
{
    /// <summary>The colors, packed as <see cref="WGChatStyle.Pack"/> does.</summary>
    public int[] Colors;

    public WGColorSwatch(int[] colors)
    {
        Colors = colors;
        MinSize = new Vector2(16, 12);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var width = PixelSize.X;
        for (var x = 0; x < width; x++)
        {
            var color = WGChatStyle.Unpack(WGChatStyle.Blend(Colors, x, width));
            handle.DrawRect(new UIBox2(x, 0, x + 1, PixelSize.Y), color);
        }
    }
}
