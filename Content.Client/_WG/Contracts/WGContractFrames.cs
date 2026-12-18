using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Contracts;

/// <summary>The corners of a frame, for cutting or leaving out.</summary>
[Flags]
public enum WGContractCorner : byte
{
    None = 0,
    TopLeft = 1,
    TopRight = 2,
    BottomRight = 4,
    BottomLeft = 8,
    All = 15,
}

/// <summary>The board's drawn ornaments: dial ticks, meter rungs, the anchor's hexagon, a dial's pointer and corner brackets.</summary>
public static class WGContractOrnament
{
    private static readonly DrawVertexUV2DColor[] Triangle = new DrawVertexUV2DColor[3];

    /// <summary>Upright ticks standing on a box's bottom edge, as on a tuning dial: every <paramref name="major"/>th full height, the rest half.</summary>
    public static void Dial(DrawingHandleScreen handle, UIBox2 box, Color color, float scale, float gap = 4f, int major = 5)
    {
        if (box.Width <= 0f || box.Height <= 0f)
            return;

        var step = MathF.Max(2f, MathF.Round(gap * scale));
        var thick = MathF.Max(1f, MathF.Round(scale));
        var half = MathF.Round(box.Height / 2f);
        var index = 0;
        for (var x = MathF.Round(box.Left); x + thick <= box.Right; x += step, index++)
        {
            handle.DrawRect(new UIBox2(x, index % major == 0 ? box.Top : box.Top + half, x + thick, box.Bottom), color);
        }
    }

    /// <summary>Short rungs stacked down a box, as on a level meter.</summary>
    public static void Rungs(DrawingHandleScreen handle, UIBox2 box, Color color, float scale, float gap = 3f)
    {
        if (box.Width <= 0f || box.Height <= 0f)
            return;

        var step = MathF.Max(2f, MathF.Round(gap * scale));
        var thick = MathF.Max(1f, MathF.Round(scale));
        for (var y = MathF.Round(box.Top); y + thick <= box.Bottom; y += step)
        {
            handle.DrawRect(new UIBox2(box.Left, y, box.Right, y + thick), color);
        }
    }

    /// <summary>The anchor mark, as in the board's header: a small hexagon round a dot.</summary>
    public static void Anchor(DrawingHandleScreen handle, Vector2 centre, float radius, Color color, float scale)
    {
        var points = WGContractKeyIcon.HexPoints(centre, radius, -MathF.PI / 2f);
        for (var i = 0; i < 6; i++)
        {
            WGContractKeyIcon.Thick(handle, points[i], points[(i + 1) % 6], color, 1.3f * scale);
        }

        var dot = MathF.Max(1f, MathF.Round(scale));
        handle.DrawRect(new UIBox2(centre - new Vector2(dot), centre + new Vector2(dot)), color);
    }

    /// <summary>A dial's pointer: a small triangle with its tip on a point, pointing down.</summary>
    public static void Pointer(DrawingHandleScreen handle, Vector2 tip, float size, Color color)
    {
        Fill(handle, tip, tip + new Vector2(-size, -size), tip + new Vector2(size, -size), color);
    }

    /// <summary>Bracket marks in a box's corners, leaving out any in <paramref name="skip"/>.</summary>
    public static void Brackets(DrawingHandleScreen handle, UIBox2 box, Color color, float length, float width,
        WGContractCorner skip = WGContractCorner.None)
    {
        var arm = MathF.Min(length, MathF.Min(box.Width, box.Height) / 2f);
        if ((skip & WGContractCorner.TopLeft) == 0)
        {
            handle.DrawRect(new UIBox2(box.Left, box.Top, box.Left + arm, box.Top + width), color);
            handle.DrawRect(new UIBox2(box.Left, box.Top, box.Left + width, box.Top + arm), color);
        }

        if ((skip & WGContractCorner.TopRight) == 0)
        {
            handle.DrawRect(new UIBox2(box.Right - arm, box.Top, box.Right, box.Top + width), color);
            handle.DrawRect(new UIBox2(box.Right - width, box.Top, box.Right, box.Top + arm), color);
        }

        if ((skip & WGContractCorner.BottomRight) == 0)
        {
            handle.DrawRect(new UIBox2(box.Right - arm, box.Bottom - width, box.Right, box.Bottom), color);
            handle.DrawRect(new UIBox2(box.Right - width, box.Bottom - arm, box.Right, box.Bottom), color);
        }

        if ((skip & WGContractCorner.BottomLeft) == 0)
        {
            handle.DrawRect(new UIBox2(box.Left, box.Bottom - width, box.Left + arm, box.Bottom), color);
            handle.DrawRect(new UIBox2(box.Left, box.Bottom - arm, box.Left + width, box.Bottom), color);
        }
    }

    /// <summary>A filled triangle.</summary>
    public static void Fill(DrawingHandleScreen handle, Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        Triangle[0] = new DrawVertexUV2DColor(a, Vector2.Zero, color);
        Triangle[1] = new DrawVertexUV2DColor(b, Vector2.Zero, color);
        Triangle[2] = new DrawVertexUV2DColor(c, Vector2.Zero, color);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, Triangle);
    }

    /// <summary>A box filled in one colour, with the given corners cut off at 45 degrees.</summary>
    public static void CutFill(DrawingHandleScreen handle, UIBox2 box, float cut, WGContractCorner corners, Color color)
    {
        cut = MathF.Min(cut, MathF.Min(box.Width, box.Height) / 2f);
        var tl = (corners & WGContractCorner.TopLeft) != 0 ? cut : 0f;
        var tr = (corners & WGContractCorner.TopRight) != 0 ? cut : 0f;
        var br = (corners & WGContractCorner.BottomRight) != 0 ? cut : 0f;
        var bl = (corners & WGContractCorner.BottomLeft) != 0 ? cut : 0f;
        var top = MathF.Max(tl, tr);
        var bottom = MathF.Max(bl, br);
        handle.DrawRect(new UIBox2(box.Left, box.Top + top, box.Right, box.Bottom - bottom), color);
        if (top > 0f)
        {
            handle.DrawRect(new UIBox2(box.Left + tl, box.Top, box.Right - tr, box.Top + top), color);
            if (tl > 0f)
                Fill(handle, new Vector2(box.Left + tl, box.Top), new Vector2(box.Left, box.Top + tl), new Vector2(box.Left + tl, box.Top + tl), color);
            if (tr > 0f)
                Fill(handle, new Vector2(box.Right - tr, box.Top), new Vector2(box.Right, box.Top + tr), new Vector2(box.Right - tr, box.Top + tr), color);
        }

        if (bottom > 0f)
        {
            handle.DrawRect(new UIBox2(box.Left + bl, box.Bottom - bottom, box.Right - br, box.Bottom), color);
            if (bl > 0f)
                Fill(handle, new Vector2(box.Left + bl, box.Bottom), new Vector2(box.Left, box.Bottom - bl), new Vector2(box.Left + bl, box.Bottom - bl), color);
            if (br > 0f)
                Fill(handle, new Vector2(box.Right - br, box.Bottom), new Vector2(box.Right, box.Bottom - br), new Vector2(box.Right - br, box.Bottom - br), color);
        }
    }

    /// <summary>A box's outline, one pixel inside it, with the given corners cut off at 45 degrees; takes the colour unlit.</summary>
    public static void CutLine(DrawingHandleScreen handle, UIBox2 box, float cut, WGContractCorner corners, Color color, float width)
    {
        cut = MathF.Min(cut, MathF.Min(box.Width, box.Height) / 2f);
        var tl = (corners & WGContractCorner.TopLeft) != 0 ? cut : 0f;
        var tr = (corners & WGContractCorner.TopRight) != 0 ? cut : 0f;
        var br = (corners & WGContractCorner.BottomRight) != 0 ? cut : 0f;
        var bl = (corners & WGContractCorner.BottomLeft) != 0 ? cut : 0f;
        // The edges are lit here and the slants by Thick, so a faded outline fades evenly all round.
        var edge = WGContractTheme.Lit(color);
        handle.DrawRect(new UIBox2(box.Left + tl, box.Top, box.Right - tr, box.Top + width), edge);
        handle.DrawRect(new UIBox2(box.Right - width, box.Top + tr, box.Right, box.Bottom - br), edge);
        handle.DrawRect(new UIBox2(box.Left + bl, box.Bottom - width, box.Right - br, box.Bottom), edge);
        handle.DrawRect(new UIBox2(box.Left, box.Top + tl, box.Left + width, box.Bottom - bl), edge);
        var half = width / 2f;
        var slant = width * 1.4f;
        if (tl > 0f)
            WGContractKeyIcon.Thick(handle, new Vector2(box.Left + half, box.Top + tl), new Vector2(box.Left + tl, box.Top + half), color, slant);
        if (tr > 0f)
            WGContractKeyIcon.Thick(handle, new Vector2(box.Right - tr, box.Top + half), new Vector2(box.Right - half, box.Top + tr), color, slant);
        if (br > 0f)
            WGContractKeyIcon.Thick(handle, new Vector2(box.Right - half, box.Bottom - br), new Vector2(box.Right - br, box.Bottom - half), color, slant);
        if (bl > 0f)
            WGContractKeyIcon.Thick(handle, new Vector2(box.Left + bl, box.Bottom - half), new Vector2(box.Left + half, box.Bottom - bl), color, slant);
    }
}

/// <summary>A panel's frame: a fill and line, with any of bracket or cut corners, a left bar or rung gutter, and a ticked foot.</summary>
public sealed class WGContractFrameBox : StyleBox
{
    public Color Fill = Color.Transparent;

    /// <summary>The fill at the bottom, shading down from <see cref="Fill"/>; only for a frame with no cut corners.</summary>
    public Color? FillBottom;

    /// <summary>The fill at the right edge, fading across from <see cref="Fill"/>; drawn square, so end it on what lies behind.</summary>
    public Color? FillRight;

    /// <summary>What the fill is laid over, for a fill that is not solid.</summary>
    public Color Under = WGContractTheme.Panel;

    public Color? Line;

    /// <summary>The colour of bracket marks in the corners that are not cut.</summary>
    public Color? Corners;
    public float CornerLength = 7f;

    public float Cut;
    public WGContractCorner CutCorners = WGContractCorner.None;

    /// <summary>An accent bar down the left edge.</summary>
    public Color? Bar;
    public float BarWidth = 3f;

    /// <summary>A gutter of rungs down the left edge, closed by a line.</summary>
    public Color? Gutter;
    public float GutterWidth = 7f;

    /// <summary>A thin rule along the bottom edge only.</summary>
    public Color? Rule;

    /// <summary>A dial's ticks standing along the bottom edge.</summary>
    public Color? Foot;

    private static readonly DrawVertexUV2DColor[] Fade = new DrawVertexUV2DColor[4];

    /// <summary>Sets what the frame holds inside its brackets or line, so a filled child leaves them showing.</summary>
    protected override float GetDefaultContentMargin(Margin margin)
    {
        return Corners != null ? 2f : Line != null ? 1f : 0f;
    }

    protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
    {
        var cut = Cut * uiScale;
        var cuts = cut > 0f ? CutCorners : WGContractCorner.None;
        var pixel = MathF.Max(1f, MathF.Round(uiScale));
        if (FillRight is { } right)
        {
            Fade[0] = new DrawVertexUV2DColor(box.TopLeft, Vector2.Zero, WGContractTheme.Lit(Fill, Under));
            Fade[1] = new DrawVertexUV2DColor(box.BottomLeft, Vector2.Zero, WGContractTheme.Lit(Fill, Under));
            Fade[2] = new DrawVertexUV2DColor(box.TopRight, Vector2.Zero, WGContractTheme.Lit(right, Under));
            Fade[3] = new DrawVertexUV2DColor(box.BottomRight, Vector2.Zero, WGContractTheme.Lit(right, Under));
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, Fade);
        }
        else if (Fill.A > 0.001f || FillBottom != null)
        {
            if (cuts != WGContractCorner.None)
                WGContractOrnament.CutFill(handle, box, cut, cuts, WGContractTheme.Lit(Fill, Under));
            else if (FillBottom is { } bottom)
                WGContractTheme.Gradient(handle, box, Fill, bottom, Under);
            else
                handle.DrawRect(box, WGContractTheme.Lit(Fill, Under));
        }

        if (Gutter is { } gutter)
        {
            var rungs = new UIBox2(box.Left + pixel * 2f, box.Top + pixel * 3f, box.Left + (GutterWidth - 2f) * uiScale, box.Bottom - pixel * 2f);
            WGContractOrnament.Rungs(handle, rungs, gutter, uiScale);
            handle.DrawRect(new UIBox2(box.Left + GutterWidth * uiScale, box.Top, box.Left + GutterWidth * uiScale + pixel, box.Bottom), gutter);
        }

        if (Foot is { } foot)
        {
            WGContractOrnament.Dial(handle, new UIBox2(box.Left, box.Bottom - 5f * uiScale, box.Right, box.Bottom - pixel), foot, uiScale);
            handle.DrawRect(new UIBox2(box.Left, box.Bottom - pixel, box.Right, box.Bottom), foot);
        }

        if (Rule is { } rule)
            handle.DrawRect(new UIBox2(box.Left, box.Bottom - pixel, box.Right, box.Bottom), rule);

        if (Line is { } line)
            WGContractOrnament.CutLine(handle, box, cut, cuts, line, pixel);

        if (Bar is { } bar)
        {
            var top = (cuts & WGContractCorner.TopLeft) != 0 ? cut : 0f;
            var bottom = (cuts & WGContractCorner.BottomLeft) != 0 ? cut : 0f;
            handle.DrawRect(new UIBox2(box.Left, box.Top + top, box.Left + BarWidth * uiScale, box.Bottom - bottom), bar);
        }

        if (Corners is { } corners)
            WGContractOrnament.Brackets(handle, box, corners, CornerLength * uiScale, MathF.Max(1f, MathF.Round(2f * uiScale)), cuts);
    }
}

/// <summary>A section's heading: a double chevron, the name in spaced capitals, then a rule out to a tick mark at the edge.</summary>
public sealed class WGContractSection : Control
{
    private const float MarkWidth = 15f;
    private const float RuleGap = 10f;

    private readonly string _text;
    private readonly Font _font;
    private readonly float _spacing;

    public Color Color;

    /// <summary>The chevrons' colour.</summary>
    public Color Mark = WGContractTheme.Amber;

    public WGContractSection(string text, Font font, Color color, float spacing)
    {
        _text = text;
        _font = font;
        _spacing = spacing;
        Color = color;
        HorizontalExpand = true;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var text = WGContractTheme.MeasureSpaced(_font, _text, UIScale, _spacing) / UIScale;
        var width = MathF.Min(text.X + MarkWidth, float.IsFinite(availableSize.X) ? availableSize.X : text.X + MarkWidth);
        return new Vector2(width, text.Y);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var middle = MathF.Round(PixelSize.Y / 2f);
        var reach = 3.5f * UIScale;
        for (var i = 0; i < 2; i++)
        {
            var x = (1f + i * 5f) * UIScale;
            WGContractKeyIcon.Thick(handle, new Vector2(x, middle - reach), new Vector2(x + reach, middle), Mark, 1.6f * UIScale);
            WGContractKeyIcon.Thick(handle, new Vector2(x + reach, middle), new Vector2(x, middle + reach), Mark, 1.6f * UIScale);
        }

        var end = MarkWidth * UIScale + WGContractTheme.DrawSpaced(handle, _font, new Vector2(MarkWidth * UIScale, 0f), _text, Color, UIScale, _spacing);
        var from = end + RuleGap * UIScale;
        var pixel = MathF.Max(1f, MathF.Round(UIScale));
        var cap = 5f * UIScale;
        if (PixelSize.X - from < cap * 2f)
            return;

        handle.DrawRect(new UIBox2(from, middle, PixelSize.X - cap, middle + pixel), WGContractTheme.Line);
        handle.DrawRect(new UIBox2(PixelSize.X - cap, middle - pixel, PixelSize.X, middle + pixel * 2f), WGContractTheme.LineStrong);
    }
}

/// <summary>A rule broken in its middle by the anchor mark, brighter where it meets the mark.</summary>
public sealed class WGContractDivider : Control
{
    public Color Line = WGContractTheme.Line;
    public Color Mark = WGContractTheme.Dash;

    public WGContractDivider()
    {
        MinHeight = 12;
        HorizontalExpand = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var unit = MathF.Max(1f, MathF.Round(UIScale));
        var middle = new Vector2(MathF.Round(PixelSize.X / 2f), MathF.Round(PixelSize.Y / 2f));
        var gap = 11f * UIScale;
        var bright = 36f * UIScale;
        var y = middle.Y - unit / 2f;
        handle.DrawRect(new UIBox2(0f, y, middle.X - gap - bright, y + unit), Line);
        handle.DrawRect(new UIBox2(middle.X + gap + bright, y, PixelSize.X, y + unit), Line);
        handle.DrawRect(new UIBox2(MathF.Max(0f, middle.X - gap - bright), y, middle.X - gap, y + unit), Mark);
        handle.DrawRect(new UIBox2(middle.X + gap, y, MathF.Min(PixelSize.X, middle.X + gap + bright), y + unit), Mark);
        WGContractOrnament.Anchor(handle, middle, 5f * UIScale, Mark, UIScale);
    }
}

/// <summary>What lies behind the board's pages: a dark field lit warm from its lower left and cool from its upper right.</summary>
public sealed class WGContractBackdrop : Control
{
    private const int Spokes = 16;

    private static readonly DrawVertexUV2DColor[] Light = new DrawVertexUV2DColor[Spokes + 2];

    public WGContractBackdrop()
    {
        RectClipContent = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = (Vector2) PixelSize;
        handle.DrawRect(new UIBox2(Vector2.Zero, size), WGContractTheme.Window);
        Glow(handle, new Vector2(0f, size.Y), size.Y * 1.1f, WGContractTheme.Amber.WithAlpha(0.16f));
        Glow(handle, new Vector2(size.X, 0f), size.Y, WGContractTheme.Teal.WithAlpha(0.1f));
    }

    /// <summary>A soft round light: a colour at a point, fading to nothing at a radius.</summary>
    private static void Glow(DrawingHandleScreen handle, Vector2 at, float radius, Color color)
    {
        var edge = color.WithAlpha(0f);
        Light[0] = new DrawVertexUV2DColor(at, Vector2.Zero, WGContractTheme.Lit(color, WGContractTheme.Window));
        for (var i = 0; i <= Spokes; i++)
        {
            var angle = MathF.Tau * i / Spokes;
            Light[i + 1] = new DrawVertexUV2DColor(at + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius, Vector2.Zero, edge);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, Texture.White, Light);
    }
}

/// <summary>A page's name set large and faint across the foot of the board, over its pages.</summary>
public sealed class WGContractWatermark : Control
{
    private string _title = string.Empty;

    public WGContractWatermark()
    {
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Ignore;
    }

    /// <summary>The page's name, drawn in capitals.</summary>
    public string Title
    {
        set => _title = value.ToUpperInvariant();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_title.Length == 0)
            return;

        // Kept small enough at a large UI scale that each letter fits on one of the engine's 256-pixel glyph sheets.
        var font = WGContractTheme.Display((int) MathF.Min(150f, 340f / UIScale));
        var at = new Vector2(-6f * UIScale, PixelSize.Y - font.GetLineHeight(UIScale) * 0.84f);
        WGContractTheme.DrawSpacedRaw(handle, font, at, _title, Color.White.WithAlpha(0.05f), UIScale, 0.03f);
    }
}
