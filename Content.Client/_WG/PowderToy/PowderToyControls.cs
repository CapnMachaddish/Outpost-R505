using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.PowderToy.Engine;
using Content.Client._WG.Stylesheets;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.PowderToy;

/// <summary>The fonts and colours of the window, from the player's Wolfgate style.</summary>
public sealed class PowderToyStyle
{
    public readonly WolfgateSkin Skin;
    public readonly Font Small;
    public readonly Font Mono;
    public readonly Font MonoSmall;

    public PowderToyStyle(WolfgateSkin skin, IResourceCache cache)
    {
        Skin = skin;
        Small = cache.NotoStack(size: 10);
        Mono = cache.GetFont(skin.MonoFonts, 11);
        MonoSmall = cache.GetFont(skin.MonoFonts, 10);
    }

    public StyleBoxFlat Panel(Color fill, Color edge, float margin)
    {
        var box = new StyleBoxFlat { BackgroundColor = fill, BorderColor = edge, BorderThickness = new Thickness(1) };
        box.SetContentMarginOverride(StyleBox.Margin.All, margin);
        return box;
    }

    public Label Muted(string text, bool small = false)
    {
        var label = new Label { Text = text, FontColorOverride = Skin.TextMuted };
        if (small)
            label.FontOverride = Small;

        return label;
    }

    public Label Number() => new() { FontOverride = MonoSmall, FontColorOverride = Skin.Text };
}

/// <summary>A button with an icon, words that can be hidden, and an arrow if it opens a menu.</summary>
public sealed class PowderToyButton : ContainerButton
{
    public readonly Label Icon;
    public readonly Label Caption;
    public readonly BoxContainer Row;

    public PowderToyButton(string? icon, string text, Color? arrow = null)
    {
        AddStyleClass(StyleClassButton);
        Icon = icon == null ? new Label { Visible = false } : WGFontAwesome.Label(icon, 10);
        Icon.MinWidth = 16;
        Icon.VerticalAlignment = VAlignment.Center;
        Icon.Align = Label.AlignMode.Center;
        Caption = new Label { Text = text };
        Row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Children = { Icon, Caption },
        };
        if (arrow != null)
        {
            var caret = WGFontAwesome.Label("caret-down", 10);
            caret.VerticalAlignment = VAlignment.Center;
            caret.FontColorOverride = arrow;
            Row.AddChild(caret);
        }

        AddChild(Row);
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        Modulate = Color.White.WithAlpha(Disabled ? 0.45f : 1f);
    }
}

/// <summary>
/// One thing to paint with, in its own colour. Left click and right click choose it for that button, and an outline shows
/// which has it.
/// </summary>
public sealed class PowderToyTile : BaseButton
{
    private const float ElementWidth = 62;
    private const float WallWidth = 150;
    private const float ToolWidth = 178;
    private const float SwatchSize = 16;

    private readonly PowderToyStyle _style;
    private readonly Label _label = new() { ClipText = true, HorizontalExpand = true };
    private Color _fill;
    private int _pattern = -1;

    public PowderToyItem Item { get; private set; } = default!;
    public bool OnLeft;
    public bool OnRight;

    /// <summary>The mouse went on or off the tile.</summary>
    public event Action<bool>? Hovered;

    public PowderToyTile(PowderToyStyle style, PowderToyItem item, bool chip = false)
    {
        _style = style;
        EnableAllKeybinds = true;
        SetHeight = 26;
        AddChild(_label);
        Set(item, chip);
    }

    /// <summary>Shows another item. A chip fills the width it is given and never shows a pattern.</summary>
    public void Set(PowderToyItem item, bool chip = false)
    {
        Item = item;
        _label.Text = item.Name;
        _pattern = item.Brush.Kind == PowderToyBrushKind.Wall && !chip ? item.Brush.Id : -1;
        var element = item.Brush.Kind == PowderToyBrushKind.Element && item.Brush != PowderToyBrush.Eraser;
        _fill = element ? item.Colour : _style.Skin.ButtonDefault;
        _label.FontOverride = element ? _style.Mono : _style.Small;
        _label.FontColorOverride = element && Luminance(item.Colour) > 0.179f ? Color.Black : element ? Color.White : _style.Skin.Text;
        _label.Align = element || chip ? Label.AlignMode.Center : Label.AlignMode.Left;
        _label.Margin = new Thickness(_pattern >= 0 ? SwatchSize + 14 : element || chip ? 3 : 10, 0, 3, 0);
        if (!chip)
            SetWidth = element ? ElementWidth : item.Brush.Kind == PowderToyBrushKind.Wall ? WallWidth : ToolWidth;
    }

    // Only the two mouse buttons, or walking keys would press the tile under the mouse.
    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.UIClick || args.Function == EngineKeyFunctions.UIRightClick)
            base.KeyBindDown(args);
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.UIClick || args.Function == EngineKeyFunctions.UIRightClick)
            base.KeyBindUp(args);
    }

    protected override void MouseEntered()
    {
        base.MouseEntered();
        Hovered?.Invoke(true);
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        Hovered?.Invoke(false);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        UIBox2 box = PixelSizeBox;
        var line = MathF.Max(1, MathF.Round(UIScale));
        handle.DrawRect(box, _fill);
        Frame(handle, box, line, IsHovered ? Color.White : Color.White.WithAlpha(0.16f));
        if (_pattern >= 0)
            DrawPattern(handle, line);

        // Outside the tile, so that it shows whatever colour the tile is.
        if (OnLeft)
            Frame(handle, Grown(box, line * 3), line * 2, _style.Skin.Accent);
        else if (OnRight)
            Dots(handle, Grown(box, line * 3), line * 2, _style.Skin.Text);
    }

    private void DrawPattern(DrawingHandleScreen handle, float line)
    {
        var size = MathF.Round(SwatchSize * UIScale);
        var corner = new Vector2(MathF.Round(8 * UIScale), MathF.Round((PixelHeight - size) / 2f));
        var box = UIBox2.FromDimensions(corner, new Vector2(size, size));
        var style = PowderTables.WallLooks[_pattern].Style;
        handle.DrawRect(box, style == 3 ? Item.Colour : style == 4 ? Color.FromHex("#202020") : Color.FromHex("#0a0a0a"));

        const int cells = 8;
        var cell = size / cells;
        for (var y = 0; y < cells && style != 3 && _pattern != PowderWall.None; y++)
        {
            for (var x = 0; x < cells; x++)
            {
                var filled = style == 4 ? (x + cells - y) % 4 == 0 : y % 2 == 0 && x % 2 == (style == 1 ? y / 2 % 2 : 0);
                if (filled)
                    handle.DrawRect(UIBox2.FromDimensions(corner + new Vector2(x, y) * cell, new Vector2(cell, cell)), Item.Colour);
            }
        }

        Frame(handle, box, line, Color.White.WithAlpha(0.22f));
    }

    private static UIBox2 Grown(UIBox2 box, float by) => new(box.Left - by, box.Top - by, box.Right + by, box.Bottom + by);

    private static void Frame(DrawingHandleScreen handle, UIBox2 box, float width, Color colour)
    {
        handle.DrawRect(new UIBox2(box.Left, box.Top, box.Right, box.Top + width), colour);
        handle.DrawRect(new UIBox2(box.Left, box.Bottom - width, box.Right, box.Bottom), colour);
        handle.DrawRect(new UIBox2(box.Left, box.Top + width, box.Left + width, box.Bottom - width), colour);
        handle.DrawRect(new UIBox2(box.Right - width, box.Top + width, box.Right, box.Bottom - width), colour);
    }

    private static void Dots(DrawingHandleScreen handle, UIBox2 box, float width, Color colour)
    {
        var dot = new Vector2(width, width);
        for (var x = box.Left; x <= box.Right - width; x += width * 2)
        {
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(x, box.Top), dot), colour);
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(x, box.Bottom - width), dot), colour);
        }

        for (var y = box.Top + width * 2; y <= box.Bottom - width * 2; y += width * 2)
        {
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(box.Left, y), dot), colour);
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(box.Right - width, y), dot), colour);
        }
    }

    /// <summary>How bright a colour looks, from 0 to 1.</summary>
    private static float Luminance(Color colour)
    {
        var linear = Color.FromSrgb(colour);
        return 0.2126f * linear.R + 0.7152f * linear.G + 0.0722f * linear.B;
    }
}

/// <summary>A thin bar that fills from the left.</summary>
public sealed class PowderToyMeter : Control
{
    private readonly PowderToyStyle _style;

    public float Ratio;
    public Color Colour;

    public PowderToyMeter(PowderToyStyle style)
    {
        _style = style;
        MinHeight = 6;
        VerticalAlignment = VAlignment.Center;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var line = MathF.Max(1, MathF.Round(UIScale));
        UIBox2 box = PixelSizeBox;
        var inside = new UIBox2(box.Left + line, box.Top + line, box.Right - line, box.Bottom - line);
        handle.DrawRect(box, _style.Skin.Edge);
        handle.DrawRect(inside, _style.Skin.Ink);
        handle.DrawRect(UIBox2.FromDimensions(inside.TopLeft, new Vector2(inside.Width * Math.Clamp(Ratio, 0, 1), inside.Height)), Colour);
    }
}

/// <summary>A small live picture of the game in one view.</summary>
public sealed partial class PowderToyThumbnail : Control
{
    [Dependency] private IClyde _clyde = default!;

    private readonly PowderToyScreen _screen;
    private readonly PowderView _view;
    private readonly Rgba32[] _pixels = new Rgba32[PowderToySession.ThumbnailWidth * PowderToySession.ThumbnailHeight];
    private OwnedTexture? _texture;
    private int _seen;

    public PowderToyThumbnail(PowderToyScreen screen, PowderView view)
    {
        IoCManager.InjectDependencies(this);
        _screen = screen;
        _view = view;
        SetSize = new Vector2(PowderToySession.ThumbnailWidth, PowderToySession.ThumbnailHeight);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _texture?.Dispose();
        _texture = null;
        _seen = 0;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_screen.Session is not { } session)
            return;

        var version = session.TakeThumbnail(_view, _seen, _pixels);
        if (version == _seen)
            return;

        _seen = version;
        var size = new Vector2i(PowderToySession.ThumbnailWidth, PowderToySession.ThumbnailHeight);
        _texture ??= _clyde.CreateBlankTexture<Rgba32>(size, "powder-toy-view", TextureLoadParameters.Default with
        {
            SampleParameters = new TextureSampleParameters { Filter = true },
        });
        _texture.SetSubImage<Rgba32>(Vector2i.Zero, size, _pixels);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        handle.DrawRect(PixelSizeBox, Color.Black);
        if (_texture != null)
            handle.DrawTextureRect(_texture, PixelSizeBox);
    }
}
