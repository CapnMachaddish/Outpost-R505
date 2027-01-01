using System.Globalization;
using System.Numerics;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Lattice;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Contracts;

/// <summary>The board's theme: colours, fonts and small parts.</summary>
public static class WGContractTheme
{
    public static readonly Color Amber = Color.FromHex("#f0b45c");
    public static readonly Color AmberTop = Color.FromHex("#f6c271");
    public static readonly Color AmberBottom = Color.FromHex("#e09a3c");
    public static readonly Color AmberInk = Color.FromHex("#17120a");
    public static readonly Color Sky = Color.FromHex("#07080c");
    public static readonly Color Window = Color.FromHex("#0a0b10");
    public static readonly Color Panel = Color.FromHex("#101217");
    public static readonly Color Ink = Color.FromHex("#0c0e12");
    public static readonly Color Raised = Color.FromHex("#1c2028");
    public static readonly Color Line = Color.FromHex("#2a2f3a");
    public static readonly Color LineStrong = Color.FromHex("#3a414d");
    public static readonly Color LineSoft = Color.FromHex("#22262f");
    public static readonly Color White = Color.FromHex("#f3f5f8");
    public static readonly Color Light = Color.FromHex("#e2e6ed");
    public static readonly Color Soft = Color.FromHex("#c2c8d2");
    public static readonly Color Muted = Color.FromHex("#9aa3b2");
    public static readonly Color Faint = Color.FromHex("#8c95a4");
    public static readonly Color Dash = Color.FromHex("#6f7787");
    public static readonly Color Teal = Color.FromHex("#66d1c1");
    public static readonly Color TealLine = Color.FromHex("#24504a");
    public static readonly Color Lattice = Color.FromHex("#a58aff");
    public static readonly Color Goal = Color.FromHex("#e8823e");
    public static readonly Color Twist = Color.FromHex("#7aa3f0");
    public static readonly Color LockBack = Color.FromHex("#24121a");
    public static readonly Color LockLine = Color.FromHex("#7a3b4f");
    public static readonly Color LockText = Color.FromHex("#f3c6d0");
    public static readonly Color Coda = Color.FromHex("#ff6f8a");
    public static readonly Color Bad = Color.FromHex("#e2706f");

    /// <summary>Each band's colour from the centre out: Unison, Detune, Dissonance, Feedback, the Coda.</summary>
    public static readonly Color[] BandColors =
    {
        Color.FromHex("#66d1c1"),
        Color.FromHex("#7aa3f0"),
        Color.FromHex("#a98aff"),
        Color.FromHex("#e070c4"),
        Color.FromHex("#ff5a7a"),
    };

    public static Color BandColor(int index) => BandColors[Math.Clamp(index, 0, BandColors.Length - 1)];

    /// <summary>A band's colour by its name, from the board's bands; grey if it is not one of them.</summary>
    public static Color BandColor(WGContractMapContext? context, string? band)
    {
        if (context == null || band == null)
            return Faint;

        var index = context.Bands.FindIndex(b => b.Name == band);
        return index < 0 ? Faint : BandColor(index);
    }

    private static readonly Dictionary<(string, int), Font> Fonts = new();

    /// <summary>A pixel size as the engine's font size, in points at 96 DPI.</summary>
    public static int Pt(float px) => Math.Max(1, (int) MathF.Round(px * 0.75f));

    /// <summary>The display face for headings, numbers and markers, at a size in pixels.</summary>
    public static Font Display(int px) => Load("/Fonts/Iceberg/Iceberg-Regular.ttf", Pt(px));

    public static Font Mono(int px, bool bold = false) =>
        Load(bold ? "/Fonts/RobotoMono/RobotoMono-Bold.ttf" : "/Fonts/RobotoMono/RobotoMono-Regular.ttf", Pt(px));

    public static Font Sans(int px, bool bold = false) =>
        Load(bold ? "/Fonts/NotoSans/NotoSans-Bold.ttf" : "/Fonts/NotoSans/NotoSans-Regular.ttf", Pt(px));

    private static Font Load(string path, int size)
    {
        if (Fonts.TryGetValue((path, size), out var font))
            return font;

        font = new VectorFont(IoCManager.Resolve<IResourceCache>().GetResource<FontResource>(path), size);
        Fonts[(path, size)] = font;
        return font;
    }

    public static StyleBoxFlat Box(Color background, Color? border = null, float thickness = 1f)
    {
        var box = new StyleBoxFlat { BackgroundColor = background };
        if (border is { } edge)
        {
            box.BorderColor = edge;
            box.BorderThickness = new Thickness(thickness);
        }

        return box;
    }

    /// <summary>A framed panel: a fill and a line, with bracket marks in its corners.</summary>
    public static WGContractFrameBox Plate(Color background, Color border, Color? corners = null)
    {
        return new WGContractFrameBox { Fill = background, Line = border, Corners = corners ?? Mix(border, White, 0.4f) };
    }

    /// <summary>A small tag: a line round a fill, its top right corner cut.</summary>
    public static WGContractFrameBox Tag(Color background, Color border)
    {
        return new WGContractFrameBox { Fill = background, Line = border, Cut = 5f, CutCorners = WGContractCorner.TopRight };
    }

    /// <summary>A row that switches: lit from a bar down its left and fading across while on, an outline while off, its bottom right corner cut.</summary>
    public static WGContractFrameBox Row(bool on, Color? bar = null)
    {
        return new WGContractFrameBox
        {
            Fill = on ? Color.FromHex("#232832") : Color.Transparent, FillRight = on ? Panel : null, Line = on ? Color.FromHex("#454d5c") : Line,
            Bar = on ? bar ?? Amber : null, Cut = 7f, CutCorners = WGContractCorner.BottomRight,
        };
    }

    /// <summary>A section's heading with its chevrons and rule: SHOW, BANDS, WHERE.</summary>
    public static WGContractSection Section(string text, Color? color = null, int size = 10, float spacing = 0.2f)
    {
        return new WGContractSection(text.ToUpperInvariant(), Display(size), color ?? Muted, spacing);
    }

    /// <summary>A row of equal columns; text wraps inside its column instead of widening the row.</summary>
    public sealed class EvenRow : Container
    {
        /// <summary>The gap between columns.</summary>
        public float Separation = 8f;

        private float Column(float width)
        {
            return ChildCount == 0 ? 0f : MathF.Max(0f, (width - Separation * (ChildCount - 1)) / ChildCount);
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            var column = float.IsFinite(availableSize.X) ? Column(availableSize.X) : float.PositiveInfinity;
            var height = 0f;
            var widest = 0f;
            foreach (var child in Children)
            {
                child.Measure(new Vector2(column, float.PositiveInfinity));
                height = MathF.Max(height, child.DesiredSize.Y);
                widest = MathF.Max(widest, child.DesiredSize.X);
            }

            var width = float.IsFinite(column) ? availableSize.X : widest * ChildCount + Separation * Math.Max(0, ChildCount - 1);
            return new Vector2(width, height);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            var column = Column(finalSize.X);
            for (var i = 0; i < ChildCount; i++)
            {
                GetChild(i).Arrange(UIBox2.FromDimensions(new Vector2(i * (column + Separation), 0f), new Vector2(column, finalSize.Y)));
            }

            return finalSize;
        }
    }

    /// <summary>A right-aligned row that drops whole children from the left when they don't fit; the last child is kept longest.</summary>
    public sealed class ClipRow : Container
    {
        public ClipRow()
        {
            RectClipContent = true;
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            var height = 0f;
            foreach (var child in Children)
            {
                child.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
                height = MathF.Max(height, child.DesiredSize.Y);
            }

            return new Vector2(0f, height);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            var right = finalSize.X;
            var fits = true;
            for (var i = ChildCount - 1; i >= 0; i--)
            {
                var child = GetChild(i);
                var width = child.DesiredSize.X;
                fits &= width <= right;
                // Set out of sight to the left, where the row clips it: a label still draws its text in a rect too small.
                if (!fits)
                {
                    child.Arrange(UIBox2.FromDimensions(new Vector2(-width - 1f, 0f), child.DesiredSize));
                    continue;
                }

                right -= width;
                var height = MathF.Min(child.DesiredSize.Y, finalSize.Y);
                child.Arrange(UIBox2.FromDimensions(new Vector2(right, (finalSize.Y - height) / 2f), new Vector2(width, height)));
            }

            return finalSize;
        }
    }

    /// <summary>The part of the starfield a box shows, kept inside the texture.</summary>
    public static UIBox2 SkyRegion(Texture sky, Vector2 size, Vector2 offset)
    {
        var field = (Vector2) sky.Size;
        var scale = MathF.Max(1f, MathF.Max(size.X / field.X, size.Y / field.Y));
        var region = size / scale;
        var from = Vector2.Clamp(offset, Vector2.Zero, Vector2.Max(Vector2.Zero, field - region));
        return new UIBox2(from, from + region);
    }

    /// <summary>A label in the board's lettering. <paramref name="clip"/> cuts it short to fit, for a label that expands to fill a row.</summary>
    public static Label Text(string text, Color color, Font font, bool clip = false)
    {
        if (WGContractCoda.In(text))
            return new WGContractCodaLabel(text) { FontColorOverride = color, FontOverride = font, ClipText = clip };

        return new Label { Text = text, FontColorOverride = color, FontOverride = font, ClipText = clip };
    }

    /// <summary>The markup the board's text may use: the usual safe tags, and fonts, which a label leaves out by default.</summary>
    public static readonly Type[] Tags =
    {
        typeof(Robust.Client.UserInterface.RichText.BoldItalicTag), typeof(Robust.Client.UserInterface.RichText.BoldTag),
        typeof(Robust.Client.UserInterface.RichText.BulletTag), typeof(Robust.Client.UserInterface.RichText.ColorTag),
        typeof(Robust.Client.UserInterface.RichText.HeadingTag), typeof(Robust.Client.UserInterface.RichText.ItalicTag),
        typeof(Robust.Client.UserInterface.RichText.FontTag),
    };

    /// <summary>Text that wraps to its container, in a font prototype at a size in pixels.</summary>
    public static RichTextLabel Wrapped(string text, Color color, int size = 12, string font = "Default", Thickness? margin = null)
    {
        if (WGContractCoda.In(text))
        {
            return new WGContractCodaText($"[font=\"{font}\" size={Pt(size)}]", Robust.Shared.Utility.FormattedMessage.EscapeText(text), "[/font]", color)
            {
                Margin = margin ?? new Thickness(0),
            };
        }

        var label = new RichTextLabel { Margin = margin ?? new Thickness(0) };
        label.SetMessage(Robust.Shared.Utility.FormattedMessage.FromMarkupPermissive(
            $"[font=\"{font}\" size={Pt(size)}]{Robust.Shared.Utility.FormattedMessage.EscapeText(text)}[/font]"), Tags, color);
        return label;
    }

    /// <summary>A section's heading in spaced display capitals: SHOW, BANDS, WHERE.</summary>
    public static WGContractLetters Heading(string text, Color? color = null, int size = 10, float spacing = 0.2f)
    {
        return new WGContractLetters(text.ToUpperInvariant(), Display(size), color ?? Muted, spacing);
    }

    /// <summary>A small bordered tag in spaced display capitals: TIER 2, BOUNTY, a band with its glowing dot.</summary>
    public static PanelContainer Chip(string text, Color? dot = null, Color? color = null, Color? border = null)
    {
        var chip = new PanelContainer { PanelOverride = Tag(Color.Transparent, border ?? LineStrong), Margin = new Thickness(0, 0, 6, 6) };
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(8, 4) };
        if (dot is { } spot)
        {
            row.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Glow, spot)
            {
                MinSize = new Vector2(8, 8), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = Control.VAlignment.Center,
            });
        }

        row.AddChild(new WGContractLetters(text.ToUpperInvariant(), Display(10), color ?? Light, 0.14f));
        chip.AddChild(row);
        return chip;
    }

    /// <summary>Share of a garbling band's usual garbling an offer's title takes, so it still reads in part.</summary>
    private const float TitleGarble = 0.5f;

    private static WGContractMapContext? _anchorsFor;
    private static readonly List<(Vector2 Position, float Strength)> FieldAnchors = new();

    /// <summary>A map's anchors as the Lattice's maths takes them, read again when the map changes.</summary>
    public static List<(Vector2 Position, float Strength)> Anchors(WGContractMapContext context)
    {
        if (_anchorsFor == context)
            return FieldAnchors;

        FieldAnchors.Clear();
        for (var i = 0; i < context.FieldAnchors.Count && i < context.FieldStrengths.Count; i++)
        {
            FieldAnchors.Add((context.FieldAnchors[i], context.FieldStrengths[i]));
        }

        _anchorsFor = context;
        return FieldAnchors;
    }

    /// <summary>An offer's title as shown: garbled by its area's depth in a garbling band, the same way for the same flicker.</summary>
    public static string Title(WGContractView contract, WGContractMapContext? context, int flicker = 0)
    {
        if (contract.Status != WGContractStatus.Offered || context is not { Thresholds.Count: > 0, Reach: > 0f }
            || contract.Map?.Centre is not { } at)
            return contract.Title;

        var field = WGLatticeMath.Field(at, Anchors(context), context.Reach);
        var band = WGLatticeMath.Band(field, context.Thresholds);
        if (band >= context.Bands.Count || !context.Bands[band].Garbled)
            return contract.Title;

        var depth = WGLatticeMath.Depth(field, band, context.Thresholds);
        return WGLatticeMath.Garble(contract.Title, WGLatticeMath.GarbleStrength(depth) * TitleGarble, contract.Id * 7919 + flicker);
    }

    /// <summary>A sum with grouped thousands: 55,000.</summary>
    public static string Number(int amount) => amount.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>A sum in short: 45k, 1.2M.</summary>
    public static string Short(int amount)
    {
        return amount >= 1_000_000
            ? Loc.GetString("wg-contract-short-millions", ("amount", (amount / 1_000_000f).ToString("0.#", CultureInfo.InvariantCulture)))
            : amount >= 1000
                ? Loc.GetString("wg-contract-short-thousands", ("amount", Math.Round(amount / 1000f).ToString(CultureInfo.InvariantCulture)))
                : amount.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A circle's colour as the engine needs it: circles are drawn darker than rectangles unless brightened first.</summary>
    public static Color Shape(Color color) => Color.ToSrgb(Lit(color));

    /// <summary>What faint layers sit over: the chart's dark sky, or for a shadow, the mid tone it darkens.</summary>
    private static readonly Color SkyUnder = Color.FromHex("#07080c");
    private static readonly Color ShadeUnder = Color.FromHex("#2d2533");

    private static Color _litIn;
    private static Color? _litUnder;
    private static Color _litOut;

    /// <summary>A colour at a given opacity, its alpha remapped for the engine's linear blending over <paramref name="under"/>.</summary>
    public static Color Lit(Color color, Color? under = null)
    {
        if (color.A >= 0.999f || color.A <= 0.001f)
            return color;

        if (color == _litIn && under == _litUnder)
            return _litOut;

        var back = under ?? (MathF.Max(color.R, MathF.Max(color.G, color.B)) < 0.2f ? ShadeUnder : SkyUnder);
        var sum = 0f;
        var weight = 0f;
        for (var i = 0; i < 3; i++)
        {
            var c = i == 0 ? color.R : i == 1 ? color.G : color.B;
            var b = i == 0 ? back.R : i == 1 ? back.G : back.B;
            var span = Linear(c) - Linear(b);
            sum += span * (Linear(color.A * c + (1f - color.A) * b) - Linear(b));
            weight += span * span;
        }

        _litIn = color;
        _litUnder = under;
        _litOut = weight < 1e-6f ? color : color.WithAlpha(Math.Clamp(sum / weight, 0f, 1f));
        return _litOut;
    }

    private static float Linear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);

    /// <summary>A colour at an opacity over a known solid one, flattened to the solid result.</summary>
    public static Color Mix(Color under, Color color, float alpha)
    {
        return new Color(under.R + (color.R - under.R) * alpha, under.G + (color.G - under.G) * alpha, under.B + (color.B - under.B) * alpha);
    }

    /// <summary>Steps a gradient is cut into, so each step's opacity can be remapped as <see cref="Lit"/> does.</summary>
    public const int GradientSteps = 6;

    /// <summary>Vertices reused by every gradient and glow; the engine copies them as each is drawn.</summary>
    private static readonly DrawVertexUV2DColor[] GradientStrip = new DrawVertexUV2DColor[(GradientSteps + 1) * 2];
    private static readonly DrawVertexUV2DColor[] GlowStrip = new DrawVertexUV2DColor[10];

    /// <summary>A rectangle shading from one colour at its top to another at its bottom, over <paramref name="under"/>.</summary>
    public static void Gradient(DrawingHandleScreen handle, UIBox2 box, Color top, Color bottom, Color? under = null)
    {
        var steps = top == bottom ? 1 : GradientSteps;
        var strip = GradientStrip.AsSpan(0, (steps + 1) * 2);
        for (var i = 0; i <= steps; i++)
        {
            var t = (float) i / steps;
            var color = Lit(Color.InterpolateBetween(top, bottom, t), under);
            var y = box.Top + box.Height * t;
            strip[i * 2] = new DrawVertexUV2DColor(new Vector2(box.Left, y), Vector2.Zero, color);
            strip[i * 2 + 1] = new DrawVertexUV2DColor(new Vector2(box.Right, y), Vector2.Zero, color);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, strip);
    }

    /// <summary>A soft glow round a rectangle: a frame fading from a colour at its edge to nothing <paramref name="reach"/> out.</summary>
    public static void Glow(DrawingHandleScreen handle, UIBox2 box, Color color, float reach, Color? under = null)
    {
        var clear = color.WithAlpha(0f);
        var strip = GlowStrip;
        for (var step = 0; step < GradientSteps; step++)
        {
            var near = reach * step / GradientSteps;
            var far = reach * (step + 1) / GradientSteps;
            var inner = new UIBox2(box.Left - near, box.Top - near, box.Right + near, box.Bottom + near);
            var outer = new UIBox2(box.Left - far, box.Top - far, box.Right + far, box.Bottom + far);
            var from = Lit(Color.InterpolateBetween(color, clear, (float) step / GradientSteps), under);
            var to = Lit(Color.InterpolateBetween(color, clear, (float) (step + 1) / GradientSteps), under);
            strip[0] = new DrawVertexUV2DColor(outer.TopLeft, Vector2.Zero, to);
            strip[1] = new DrawVertexUV2DColor(inner.TopLeft, Vector2.Zero, from);
            strip[2] = new DrawVertexUV2DColor(outer.TopRight, Vector2.Zero, to);
            strip[3] = new DrawVertexUV2DColor(inner.TopRight, Vector2.Zero, from);
            strip[4] = new DrawVertexUV2DColor(outer.BottomRight, Vector2.Zero, to);
            strip[5] = new DrawVertexUV2DColor(inner.BottomRight, Vector2.Zero, from);
            strip[6] = new DrawVertexUV2DColor(outer.BottomLeft, Vector2.Zero, to);
            strip[7] = new DrawVertexUV2DColor(inner.BottomLeft, Vector2.Zero, from);
            strip[8] = new DrawVertexUV2DColor(outer.TopLeft, Vector2.Zero, to);
            strip[9] = new DrawVertexUV2DColor(inner.TopLeft, Vector2.Zero, from);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, strip);
        }
    }

    /// <summary>
    /// Text with letter spacing as a share of the font size, any mention of the Coda garbled. <paramref name="split"/> gives
    /// those mentions their red and cyan copies; shadow and glow passes leave it off.
    /// </summary>
    public static float DrawSpaced(DrawingHandleScreen handle, Font font, Vector2 topLeft, string text, Color color, float scale, float spacing,
        bool split = true)
    {
        return WGContractCoda.In(text)
            ? WGContractCoda.DrawSpaced(handle, font, topLeft, text, color, scale, spacing, split)
            : DrawSpacedRaw(handle, font, topLeft, text, color, scale, spacing);
    }

    /// <summary>Text with letter spacing as a share of the font size, exactly as given.</summary>
    public static float DrawSpacedRaw(DrawingHandleScreen handle, Font font, Vector2 topLeft, string text, Color color, float scale, float spacing)
    {
        var extra = font.GetHeight(scale) * spacing;
        var baseline = new Vector2(topLeft.X, topLeft.Y + font.GetAscent(scale));
        color = Lit(color);
        foreach (var rune in text.EnumerateRunes())
        {
            baseline.X += font.DrawChar(handle, rune, baseline, scale, color) + extra;
        }

        return baseline.X - topLeft.X;
    }

    public static Vector2 MeasureSpaced(Font font, string text, float scale, float spacing)
    {
        var extra = font.GetHeight(scale) * spacing;
        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            width += (font.GetCharMetrics(rune, scale)?.Advance ?? 0) + extra;
        }

        return new Vector2(width, font.GetLineHeight(scale));
    }
}

/// <summary>A line of letter-spaced text, with an optional glow behind it.</summary>
public sealed class WGContractLetters : Control
{
    private string _text;
    private readonly Font _font;
    private readonly float _spacing;

    public Color Color;

    /// <summary>A soft glow drawn behind the letters.</summary>
    public Color? Glow;

    public WGContractLetters(string text, Font font, Color color, float spacing)
    {
        _text = text;
        _font = font;
        Color = color;
        _spacing = spacing;
    }

    public string Text
    {
        get => _text;
        set
        {
            _text = value;
            InvalidateMeasure();
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        return WGContractTheme.MeasureSpaced(_font, _text, UIScale, _spacing) / UIScale;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (Glow is { } glow)
        {
            foreach (var offset in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1) })
            {
                WGContractTheme.DrawSpaced(handle, _font, offset * UIScale, _text, glow, UIScale, _spacing, split: false);
            }
        }

        WGContractTheme.DrawSpaced(handle, _font, Vector2.Zero, _text, Color, UIScale, _spacing);
    }
}

/// <summary>A panel's background drawn as a vertical gradient, with an optional border and glow round it.</summary>
public sealed class WGContractGradient : Control
{
    public Color Top;
    public Color Bottom;
    public Color? Border;
    public Color? GlowColor;
    public float GlowReach = 14f;

    public WGContractGradient(Color top, Color bottom)
    {
        Top = top;
        Bottom = bottom;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var box = new UIBox2(Vector2.Zero, PixelSize);
        if (GlowColor is { } glow)
            WGContractTheme.Glow(handle, box, glow, GlowReach * UIScale);

        WGContractTheme.Gradient(handle, box, Top, Bottom);
        if (Border is { } border)
        {
            handle.DrawLine(box.TopLeft, box.TopRight, border);
            handle.DrawLine(box.TopRight, box.BottomRight, border);
            handle.DrawLine(box.BottomRight, box.BottomLeft, border);
            handle.DrawLine(box.BottomLeft, box.TopLeft, border);
        }
    }
}

/// <summary>A tab: its name in spaced capitals; the one shown is lit, bracketed and underlined in amber under a dial's ticks.</summary>
public sealed class WGContractTabButton : ContainerButton
{
    private const float DiamondRoom = 13f;

    private readonly WGContractLetters _label;
    private readonly float _padding;

    /// <summary>Whether the tab has a diamond before its name; the PDA's tabs have no room for one.</summary>
    private readonly bool _diamond;
    private bool _active;

    /// <summary>A tab at the board's size by default; the PDA's are smaller.</summary>
    public WGContractTabButton(int size = 12, float padding = 12f, float height = 50f)
    {
        _padding = padding;
        _diamond = padding >= 12f;
        _label = new WGContractLetters(string.Empty, WGContractTheme.Display(size), WGContractTheme.Faint, _diamond ? 0.13f : 0.16f)
        {
            Margin = new Thickness(padding + (_diamond ? DiamondRoom : 0f), 0, padding, 0), VerticalAlignment = VAlignment.Center,
        };
        AddChild(_label);
        MinHeight = height;
    }

    public string Title
    {
        set => _label.Text = value.ToUpperInvariant();
    }

    public void SetActive(bool active)
    {
        _active = active;
        _label.Color = active ? WGContractTheme.White : WGContractTheme.Faint;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var pixel = MathF.Max(1f, MathF.Round(UIScale));
        handle.DrawRect(new UIBox2(PixelSize.X - pixel, PixelSize.Y * 0.34f, PixelSize.X, PixelSize.Y * 0.66f), WGContractTheme.Line);
        var box = new UIBox2(0f, 0f, PixelSize.X - pixel, PixelSize.Y);
        var gem = new Vector2((_padding + 5f) * UIScale, MathF.Round(PixelSize.Y / 2f));
        var reach = 4.5f * UIScale;
        if (!_active)
        {
            if (DrawMode == DrawModeEnum.Hover)
                handle.DrawRect(new UIBox2(0f, PixelSize.Y - 2f * UIScale, box.Right, PixelSize.Y), WGContractTheme.LineStrong);
            if (_diamond)
                Diamond(handle, gem, reach, DrawMode == DrawModeEnum.Hover ? WGContractTheme.Soft : WGContractTheme.Dash, false);
            return;
        }

        WGContractTheme.Gradient(handle, box, WGContractTheme.Amber.WithAlpha(0.14f), WGContractTheme.Amber.WithAlpha(0.03f), WGContractTheme.Panel);
        WGContractOrnament.Dial(handle, new UIBox2(4f * UIScale, PixelSize.Y - 8f * UIScale, box.Right - 4f * UIScale, PixelSize.Y - 2f * UIScale),
            WGContractTheme.Mix(WGContractTheme.Panel, WGContractTheme.Amber, 0.5f), UIScale);
        handle.DrawRect(new UIBox2(0f, PixelSize.Y - 2f * UIScale, box.Right, PixelSize.Y), WGContractTheme.Amber);
        WGContractOrnament.Brackets(handle, new UIBox2(box.Left, box.Top + 4f * UIScale, box.Right, box.Bottom), WGContractTheme.Amber, 6f * UIScale,
            MathF.Max(1f, MathF.Round(2f * UIScale)), WGContractCorner.BottomLeft | WGContractCorner.BottomRight);
        if (_diamond)
        {
            Diamond(handle, gem, reach + 3.5f * UIScale, WGContractTheme.Mix(WGContractTheme.Panel, WGContractTheme.Amber, 0.5f), false);
            Diamond(handle, gem, reach, WGContractTheme.Amber, true);
        }
    }

    /// <summary>A diamond on a point: filled, or its outline.</summary>
    private void Diamond(DrawingHandleScreen handle, Vector2 at, float reach, Color color, bool filled)
    {
        var top = at + new Vector2(0f, -reach);
        var right = at + new Vector2(reach, 0f);
        var bottom = at + new Vector2(0f, reach);
        var left = at + new Vector2(-reach, 0f);
        if (filled)
        {
            WGContractOrnament.Fill(handle, top, right, left, color);
            WGContractOrnament.Fill(handle, bottom, left, right, color);
            return;
        }

        var width = 1.3f * UIScale;
        WGContractKeyIcon.Thick(handle, top, right, color, width);
        WGContractKeyIcon.Thick(handle, right, bottom, color, width);
        WGContractKeyIcon.Thick(handle, bottom, left, color, width);
        WGContractKeyIcon.Thick(handle, left, top, color, width);
    }
}

/// <summary>Two choices side by side in one bordered frame, the picked one filled: CHART | LIST.</summary>
public sealed class WGContractSwitch : PanelContainer
{
    private readonly List<(PanelContainer Panel, WGContractLetters Label)> _options = new();

    public event Action<int>? OnPicked;

    public WGContractSwitch(params string[] names) : this(11, 14f, 30f, names)
    {
    }

    /// <summary>A switch at a size: the board's by default, the PDA's smaller.</summary>
    public WGContractSwitch(int size, float padding, float height, params string[] names)
    {
        PanelOverride = new WGContractFrameBox
        {
            Line = WGContractTheme.LineStrong, Cut = 6f, CutCorners = WGContractCorner.TopLeft | WGContractCorner.BottomRight,
        };
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        AddChild(row);
        for (var i = 0; i < names.Length; i++)
        {
            var index = i;
            var button = new ContainerButton { MinHeight = height };
            var panel = new PanelContainer();
            var label = new WGContractLetters(names[i].ToUpperInvariant(), WGContractTheme.Mono(size), WGContractTheme.Faint, 0.1f)
            {
                Margin = new Thickness(padding, 0), VerticalAlignment = VAlignment.Center,
            };
            panel.AddChild(label);
            button.AddChild(panel);
            button.OnPressed += _ =>
            {
                Pick(index);
                OnPicked?.Invoke(index);
            };
            _options.Add((panel, label));
            row.AddChild(button);
        }

        Pick(0);
    }

    public void Pick(int index)
    {
        for (var i = 0; i < _options.Count; i++)
        {
            var (panel, label) = _options[i];
            var picked = i == index;
            // The frame's cut corners are the first choice's top left and the last one's bottom right.
            var cut = (i == 0 ? WGContractCorner.TopLeft : WGContractCorner.None)
                      | (i == _options.Count - 1 ? WGContractCorner.BottomRight : WGContractCorner.None);
            panel.PanelOverride = new WGContractFrameBox
            {
                Fill = picked ? Color.FromHex("#262b35") : Color.Transparent, Cut = 6f, CutCorners = cut,
            };
            label.Color = picked ? WGContractTheme.White : WGContractTheme.Faint;
        }
    }
}

/// <summary>A toggle on the rail: a bracketed box filled in amber, or a band's glowing dot, a name, a note and a count or state.</summary>
public sealed class WGContractToggleRow : ContainerButton
{
    private readonly PanelContainer _panel;
    private readonly WGContractKeyIcon _box;
    private readonly Label _name;
    private readonly Color _accent;
    private bool _on;

    /// <summary>A filter row; <paramref name="counted"/> sets <paramref name="right"/> in a small box, as a count rather than a state.</summary>
    public WGContractToggleRow(string name, string? note, string? right, Color? rightColor, Color? dot, bool counted = false)
    {
        _accent = dot ?? WGContractTheme.Amber;
        Margin = new Thickness(0, 0, 0, 6);
        MinHeight = 34;
        _panel = new PanelContainer();
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(13, 0, 10, 0) };
        _box = dot is { } colour
            ? new WGContractKeyIcon(WGContractKeyIcon.Kind.Glow, colour) { MinSize = new Vector2(10, 10) }
            : new WGContractKeyIcon(WGContractKeyIcon.Kind.Check, WGContractTheme.Amber) { MinSize = new Vector2(12, 12) };
        _box.VerticalAlignment = VAlignment.Center;
        _box.Margin = new Thickness(0, 0, 10, 0);
        row.AddChild(_box);
        _name = WGContractTheme.Text(name, WGContractTheme.White, WGContractTheme.Sans(12, true));
        _name.VerticalAlignment = VAlignment.Center;
        row.AddChild(_name);
        var noteLabel = WGContractTheme.Text(note == null ? string.Empty : "  " + note, WGContractTheme.Faint, WGContractTheme.Mono(10), clip: true);
        noteLabel.HorizontalExpand = true;
        noteLabel.VerticalAlignment = VAlignment.Center;
        row.AddChild(noteLabel);
        if (right != null)
        {
            var count = WGContractTheme.Text(right, rightColor ?? WGContractTheme.Muted, WGContractTheme.Mono(10));
            count.VerticalAlignment = VAlignment.Center;
            if (counted)
            {
                count.HorizontalAlignment = HAlignment.Center;
                count.Margin = new Thickness(5, 1);
                row.AddChild(new PanelContainer
                {
                    PanelOverride = new WGContractFrameBox { Fill = WGContractTheme.Ink, Line = WGContractTheme.LineStrong },
                    MinWidth = 24, VerticalAlignment = VAlignment.Center, Children = { count },
                });
            }
            else
            {
                row.AddChild(count);
            }
        }

        _panel.AddChild(row);
        AddChild(_panel);
        SetOn(true);
    }

    public bool On => _on;

    public void SetOn(bool on)
    {
        _on = on;
        _box.Ticked = on;
        _panel.PanelOverride = WGContractTheme.Row(on, _accent);
        _name.FontColorOverride = on ? WGContractTheme.White : WGContractTheme.Faint;
    }
}

/// <summary>A switch on the rail, its square knob to the right and amber while on: Only what I can take now. Compact, it sits in a row of chips.</summary>
public sealed class WGContractSwitchRow : ContainerButton
{
    private readonly WGContractKeyIcon _switch;

    public WGContractSwitchRow(string text, bool compact = false)
    {
        MinHeight = compact ? 0 : 40;
        var panel = new PanelContainer
        {
            PanelOverride = new WGContractFrameBox
            {
                Fill = WGContractTheme.Ink, Line = WGContractTheme.Line, Cut = compact ? 5f : 7f, CutCorners = WGContractCorner.BottomRight,
            },
        };
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = compact ? new Thickness(9, 5) : new Thickness(10, 0),
        };
        _switch = new WGContractKeyIcon(WGContractKeyIcon.Kind.Switch, WGContractTheme.Amber)
        {
            MinSize = compact ? new Vector2(24, 13) : new Vector2(30, 16), VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, compact ? 7 : 10, 0), Ticked = false,
        };
        row.AddChild(_switch);
        var label = WGContractTheme.Text(text, WGContractTheme.Light, WGContractTheme.Sans(compact ? 11 : 12, true));
        label.VerticalAlignment = VAlignment.Center;
        row.AddChild(label);
        panel.AddChild(row);
        AddChild(panel);
    }

    public bool On
    {
        get => _switch.Ticked;
        set => _switch.Ticked = value;
    }
}

/// <summary>A small drawn sign, as the chart draws it, for the rail, the key and the panel.</summary>
public sealed class WGContractKeyIcon : Control
{
    public enum Kind
    {
        Check,
        Glow,
        Marker,
        Story,
        Goal,
        Site,
        Route,
        Orbit,
        Locked,
        Accepted,
        Switch,
        Hex,
        Lock,
        Step,
        Chevron,
        Diamond,
    }

    private readonly Kind _kind;
    private readonly Color _color;

    /// <summary>A tick box's or switch's state, or a step's: done.</summary>
    public bool Ticked = true;

    /// <summary>A key marker's number, or a step's.</summary>
    public string? Number;

    public WGContractKeyIcon(Kind kind, Color color)
    {
        _kind = kind;
        _color = color;
        MinSize = new Vector2(18, 18);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = (Vector2) PixelSize;
        var middle = size / 2f;
        var radius = MathF.Min(size.X, size.Y) / 2f;
        var key = WGContractTheme.Soft;
        switch (_kind)
        {
            case Kind.Check:
            {
                var box = new UIBox2(middle - new Vector2(radius), middle + new Vector2(radius));
                WGContractOrnament.Brackets(handle, box, Ticked ? _color : WGContractTheme.Dash, radius * 0.75f, MathF.Max(1f, MathF.Round(1.5f * UIScale)));
                if (Ticked)
                {
                    var inset = MathF.Round(3f * UIScale);
                    handle.DrawRect(new UIBox2(box.Left + inset, box.Top + inset, box.Right - inset, box.Bottom - inset), _color);
                }

                break;
            }
            case Kind.Glow:
                handle.DrawCircle(middle, radius * 1.7f, WGContractTheme.Shape(_color.WithAlpha(0.2f)));
                handle.DrawCircle(middle, radius, WGContractTheme.Shape(_color));
                break;
            case Kind.Marker:
                Ring(handle, middle, radius - 1f, key, 2f * UIScale, 0f);
                Centred(handle, Number ?? "2", WGContractTheme.Display(9), WGContractTheme.White, middle);
                break;
            case Kind.Story:
            {
                var r = radius * 0.8f;
                var diamond = new[] { middle + new Vector2(0, -r), middle + new Vector2(r, 0), middle + new Vector2(0, r), middle + new Vector2(-r, 0) };
                for (var i = 0; i < 4; i++)
                {
                    Thick(handle, diamond[i], diamond[(i + 1) % 4], key, 2f * UIScale);
                }

                break;
            }
            case Kind.Goal:
                Hexagon(handle, middle, radius, WGContractTheme.Goal);
                break;
            case Kind.Site:
                handle.DrawCircle(middle, radius * 0.85f, WGContractTheme.Shape(key.WithAlpha(0.15f)));
                Ring(handle, middle, radius - 1f, key, 1.5f * UIScale, 0.5f);
                break;
            case Kind.Route:
                for (var x = 0f; x < size.X; x += 8f * UIScale)
                {
                    Thick(handle, new Vector2(x, middle.Y), new Vector2(MathF.Min(x + 5f * UIScale, size.X), middle.Y), key, 2f * UIScale);
                }

                break;
            case Kind.Orbit:
                Ring(handle, middle, radius - 1f, Color.FromHex("#ffbe8c").WithAlpha(0.5f), 1f * UIScale, 0.5f);
                break;
            case Kind.Locked:
                Ring(handle, middle, radius - 1f, key.WithAlpha(0.5f), 2f * UIScale, 0.5f);
                break;
            case Kind.Accepted:
                handle.DrawCircle(middle, radius * 1.35f, WGContractTheme.Shape(WGContractTheme.Amber.WithAlpha(0.25f)));
                handle.DrawCircle(middle, radius, WGContractTheme.Shape(WGContractTheme.Amber));
                break;
            case Kind.Switch:
            {
                // A squared track with a block for a knob, ticked where the knob is not.
                var track = Ticked ? _color : WGContractTheme.LineStrong;
                var pixel = MathF.Max(1f, MathF.Round(UIScale));
                var box = new UIBox2(Vector2.Zero, size);
                handle.DrawRect(box, WGContractTheme.Ink);
                var inset = pixel * 3f;
                var half = MathF.Round(size.X / 2f);
                var knob = Ticked
                    ? new UIBox2(half, inset, size.X - inset, size.Y - inset)
                    : new UIBox2(inset, inset, half, size.Y - inset);
                var rest = Ticked
                    ? new UIBox2(inset, inset, half - pixel, size.Y - inset)
                    : new UIBox2(half + pixel, inset, size.X - inset, size.Y - inset);
                WGContractOrnament.Dial(handle, rest, Ticked ? WGContractTheme.Mix(WGContractTheme.Ink, _color, 0.5f) : WGContractTheme.LineStrong, UIScale, 3f, 2);
                handle.DrawRect(knob, Ticked ? _color : WGContractTheme.Dash);
                WGContractOrnament.CutLine(handle, box, 0f, WGContractCorner.None, track, pixel);
                break;
            }
            case Kind.Hex:
            {
                var points = HexPoints(middle, radius - 1f, -MathF.PI / 2f);
                for (var i = 0; i < 6; i++)
                {
                    Thick(handle, points[i], points[(i + 1) % 6], _color, 1.4f * UIScale);
                }

                handle.DrawCircle(middle, radius * 0.3f, WGContractTheme.Shape(_color));
                break;
            }
            case Kind.Lock:
            {
                var body = new UIBox2(size.X * 0.1f, size.Y * 0.45f, size.X * 0.9f, size.Y * 0.96f);
                Frame(handle, body, _color, 1.5f * UIScale);
                var r = size.X * 0.24f;
                var shackle = new Vector2(middle.X, size.Y * 0.32f);
                Thick(handle, new Vector2(middle.X - r, body.Top), new Vector2(middle.X - r, shackle.Y), _color, 1.5f * UIScale);
                Thick(handle, new Vector2(middle.X + r, body.Top), new Vector2(middle.X + r, shackle.Y), _color, 1.5f * UIScale);
                for (var i = 0; i < 8; i++)
                {
                    var a = MathF.PI + MathF.PI * i / 8f;
                    var b = MathF.PI + MathF.PI * (i + 1) / 8f;
                    Thick(handle, shackle + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r, shackle + new Vector2(MathF.Cos(b), MathF.Sin(b)) * r,
                        _color, 1.5f * UIScale);
                }

                break;
            }
            case Kind.Step:
                if (Ticked)
                    handle.DrawCircle(middle, radius - 1f, WGContractTheme.Shape(_color));
                Ring(handle, middle, radius - 1f, _color, 2f * UIScale, 0f);
                if (Number != null)
                    Centred(handle, Number, WGContractTheme.Display(10), WGContractTheme.White, middle);
                break;
            case Kind.Diamond:
            {
                var r = radius - 1f;
                var inner = r * 0.5f;
                WGContractOrnament.Fill(handle, middle + new Vector2(0f, -inner), middle + new Vector2(inner, 0f), middle + new Vector2(-inner, 0f), _color);
                WGContractOrnament.Fill(handle, middle + new Vector2(0f, inner), middle + new Vector2(-inner, 0f), middle + new Vector2(inner, 0f), _color);
                var top = middle + new Vector2(0f, -r);
                var right = middle + new Vector2(r, 0f);
                var bottom = middle + new Vector2(0f, r);
                var left = middle + new Vector2(-r, 0f);
                Thick(handle, top, right, _color, 1.3f * UIScale);
                Thick(handle, right, bottom, _color, 1.3f * UIScale);
                Thick(handle, bottom, left, _color, 1.3f * UIScale);
                Thick(handle, left, top, _color, 1.3f * UIScale);
                break;
            }
            case Kind.Chevron:
            {
                // Pointing down while open (ticked), right while folded.
                var r = radius * 0.55f;
                var (a, tip, b) = Ticked
                    ? (middle + new Vector2(-r, -r * 0.5f), middle + new Vector2(0f, r * 0.5f), middle + new Vector2(r, -r * 0.5f))
                    : (middle + new Vector2(-r * 0.5f, -r), middle + new Vector2(r * 0.5f, 0f), middle + new Vector2(-r * 0.5f, r));
                Thick(handle, a, tip, _color, 1.5f * UIScale);
                Thick(handle, tip, b, _color, 1.5f * UIScale);
                break;
            }
        }
    }

    private void Centred(DrawingHandleScreen handle, string text, Font font, Color color, Vector2 middle)
    {
        var dims = handle.GetDimensions(font, text, UIScale);
        handle.DrawString(font, middle - dims / 2f, text, UIScale, color);
    }

    private static readonly Vector2[] HexScratch = new Vector2[6];
    private static readonly DrawVertexUV2DColor[] HexFan = new DrawVertexUV2DColor[8];

    /// <summary>A hexagon's six corners, in one array every call reuses, so use them before asking again.</summary>
    public static Vector2[] HexPoints(Vector2 middle, float radius, float start)
    {
        var points = HexScratch;
        for (var i = 0; i < 6; i++)
        {
            var angle = start + MathF.Tau * i / 6f;
            points[i] = middle + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
        }

        return points;
    }

    /// <summary>A flat hexagon, its points left and right, shading from light to dark down the goals' orange.</summary>
    public static void Hexagon(DrawingHandleScreen handle, Vector2 middle, float radius, Color color)
    {
        var points = HexPoints(middle, radius, 0f);
        var fan = HexFan;
        var light = Color.FromHex("#f19a52");
        var dark = Color.FromHex("#c9621f");
        fan[0] = new DrawVertexUV2DColor(middle, Vector2.Zero, Color.InterpolateBetween(light, dark, 0.5f));
        for (var i = 0; i < 7; i++)
        {
            var p = points[i % 6];
            var t = Math.Clamp((p.Y - (middle.Y - radius)) / (2f * radius), 0f, 1f);
            fan[i + 1] = new DrawVertexUV2DColor(p, Vector2.Zero, Color.InterpolateBetween(light, dark, t));
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, Texture.White, fan);
    }

    private static void Frame(DrawingHandleScreen handle, UIBox2 box, Color color, float width)
    {
        Thick(handle, box.TopLeft, box.TopRight, color, width);
        Thick(handle, box.TopRight, box.BottomRight, color, width);
        Thick(handle, box.BottomRight, box.BottomLeft, color, width);
        Thick(handle, box.BottomLeft, box.TopLeft, color, width);
    }

    private static readonly DrawVertexUV2DColor[] ThickQuad = new DrawVertexUV2DColor[4];

    /// <summary>A line of a width, as a strip of vertex colour.</summary>
    public static void Thick(DrawingHandleScreen handle, Vector2 from, Vector2 to, Color color, float width)
    {
        var line = to - from;
        if (line.LengthSquared() < 0.01f)
            return;

        var side = Vector2.Normalize(new Vector2(-line.Y, line.X)) * width / 2f;
        color = WGContractTheme.Lit(color);
        // Reused: the engine copies the vertices as the quad is drawn, and the chart draws thousands of dashes a frame.
        var quad = ThickQuad;
        quad[0] = new DrawVertexUV2DColor(from + side, Vector2.Zero, color);
        quad[1] = new DrawVertexUV2DColor(from - side, Vector2.Zero, color);
        quad[2] = new DrawVertexUV2DColor(to + side, Vector2.Zero, color);
        quad[3] = new DrawVertexUV2DColor(to - side, Vector2.Zero, color);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, quad);
    }

    /// <summary>A ring of a width; dashed when <paramref name="gaps"/> is the share of each dash's space left empty.</summary>
    public static void Ring(DrawingHandleScreen handle, Vector2 middle, float radius, Color color, float width, float gaps,
        int segments = 24, float phase = 0f)
    {
        for (var i = 0; i < segments; i++)
        {
            var a = phase + MathF.Tau * i / segments;
            var b = phase + MathF.Tau * (i + 1 - gaps) / segments;
            Thick(handle, middle + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius,
                middle + new Vector2(MathF.Cos(b), MathF.Sin(b)) * radius, color, width);
        }
    }
}

/// <summary>A bar split into one segment a chapter: done in the story's colour, the current one amber and glowing.</summary>
public sealed class WGContractChapterBar : Control
{
    private readonly int _count;
    private readonly int _current;
    private readonly Color _color;

    public WGContractChapterBar(int count, int current, Color color)
    {
        _count = Math.Max(1, count);
        _current = current;
        _color = color;
        MinHeight = 8;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var gap = 4f * UIScale;
        var width = (PixelSize.X - gap * (_count - 1)) / _count;
        var top = (PixelSize.Y - 4f * UIScale) / 2f;
        for (var i = 0; i < _count; i++)
        {
            var box = new UIBox2(i * (width + gap), top, i * (width + gap) + width, top + 4f * UIScale);
            var number = i + 1;
            if (number == _current)
                WGContractTheme.Glow(handle, box, WGContractTheme.Amber.WithAlpha(0.45f), 6f * UIScale);

            handle.DrawRect(box, number < _current ? _color : number == _current ? WGContractTheme.Amber : WGContractTheme.Line);
        }
    }
}

/// <summary>A thin progress bar, filled from the left in a gradient between two colours.</summary>
public sealed class WGContractProgress : Control
{
    private static readonly DrawVertexUV2DColor[] Quad = new DrawVertexUV2DColor[4];

    private readonly float _share;
    private readonly Color _from;
    private readonly Color _to;

    public WGContractProgress(float share, Color from, Color to, float height)
    {
        _share = Math.Clamp(share, 0f, 1f);
        _from = from;
        _to = to;
        MinHeight = height;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawRect(new UIBox2(Vector2.Zero, PixelSize), WGContractTheme.LineSoft);
        if (_share <= 0f)
            return;

        var box = new UIBox2(0, 0, PixelSize.X * _share, PixelSize.Y);
        var quad = Quad;
        quad[0] = new DrawVertexUV2DColor(box.TopLeft, Vector2.Zero, _from);
        quad[1] = new DrawVertexUV2DColor(box.BottomLeft, Vector2.Zero, _from);
        quad[2] = new DrawVertexUV2DColor(box.TopRight, Vector2.Zero, _to);
        quad[3] = new DrawVertexUV2DColor(box.BottomRight, Vector2.Zero, _to);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, quad);
    }
}

/// <summary>Children in rows of equal columns; text wraps to its column.</summary>
public sealed class WGContractColumns : Control
{
    public int Columns = 3;
    public float Gap = 16f;

    private float ColumnWidth(float width) => MathF.Max(0f, (width - Gap * (Columns - 1)) / Columns);

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (float.IsPositiveInfinity(availableSize.X))
            return base.MeasureOverride(availableSize);

        var width = ColumnWidth(availableSize.X);
        var height = 0f;
        var row = 0f;
        var index = 0;
        foreach (var child in Children)
        {
            child.Measure(new Vector2(width, float.PositiveInfinity));
            row = MathF.Max(row, child.DesiredSize.Y);
            index++;
            if (index % Columns != 0 && index < ChildCount)
                continue;

            height += row + (index < ChildCount ? Gap : 0f);
            row = 0f;
        }

        return new Vector2(availableSize.X, height);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var width = ColumnWidth(finalSize.X);
        var top = 0f;
        for (var start = 0; start < ChildCount; start += Columns)
        {
            var height = 0f;
            for (var i = start; i < Math.Min(start + Columns, ChildCount); i++)
            {
                height = MathF.Max(height, GetChild(i).DesiredSize.Y);
            }

            for (var i = start; i < Math.Min(start + Columns, ChildCount); i++)
            {
                var left = (i - start) * (width + Gap);
                GetChild(i).Arrange(new UIBox2(left, top, left + width, top + height));
            }

            top += height + Gap;
        }

        return finalSize;
    }
}

/// <summary>A line struck through what it covers, as a finished step is crossed out.</summary>
public sealed class WGContractStrike : Control
{
    public Color Color = WGContractTheme.Faint;

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var y = MathF.Round(PixelSize.Y / 2f + 1f * UIScale);
        handle.DrawRect(new UIBox2(0f, y, PixelSize.X, y + MathF.Max(1f, UIScale)), Color);
    }
}

/// <summary>A small toggle chip: a glowing dot and a name, bordered and lit while on, dimmed while off.</summary>
public sealed class WGContractChipToggle : ContainerButton
{
    private readonly PanelContainer _panel;
    private readonly Label _name;
    private readonly WGContractKeyIcon? _dot;
    private bool _on = true;

    public WGContractChipToggle(string text, Color? dot, int size = 12)
    {
        Margin = new Thickness(0, 0, 6, 0);
        _panel = new PanelContainer();
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(9, 5) };
        if (dot is { } color)
        {
            _dot = new WGContractKeyIcon(WGContractKeyIcon.Kind.Glow, color)
            {
                MinSize = new Vector2(7, 7), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VAlignment.Center,
            };
            row.AddChild(_dot);
        }

        _name = WGContractTheme.Text(text, WGContractTheme.Light, WGContractTheme.Sans(size, true));
        _name.VerticalAlignment = VAlignment.Center;
        row.AddChild(_name);
        _panel.AddChild(row);
        AddChild(_panel);
        SetOn(true);
    }

    public void SetOn(bool on)
    {
        _on = on;
        _panel.PanelOverride = WGContractTheme.Tag(on ? WGContractTheme.Raised : WGContractTheme.Ink, on ? WGContractTheme.LineStrong : WGContractTheme.Line);
        _name.FontColorOverride = on ? WGContractTheme.Light : WGContractTheme.Dash;
        if (_dot != null)
            _dot.Modulate = on ? Color.White : Color.White.WithAlpha(0.35f);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_on)
            _name.FontColorOverride = DrawMode == DrawModeEnum.Hover ? WGContractTheme.White : WGContractTheme.Light;
    }
}

/// <summary>A contract's marker: tier ring, story diamond or goal hexagon; amber when taken, dashed when locked.</summary>
public sealed class WGContractMarkerIcon : Control
{
    private readonly WGContractView _contract;

    public WGContractMarkerIcon(WGContractView contract)
    {
        _contract = contract;
        MinSize = new Vector2(26, 26);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var middle = (Vector2) PixelSize / 2f;
        var radius = MathF.Min(PixelSize.X, PixelSize.Y) / 2f - 1f * UIScale;
        var taken = _contract.Status == WGContractStatus.Active;
        var locked = _contract.Locked != null;
        var color = taken ? WGContractTheme.Amber : _contract.ContractorColor;
        if (_contract.Goal is { } goal)
        {
            WGContractKeyIcon.Hexagon(handle, middle, radius, WGContractTheme.Goal);
            Centred(handle, Loc.GetString("wg-contract-map-goal-percent", ("goal", goal)), WGContractTheme.Display(8), Color.FromHex("#160c05"), middle);
            return;
        }

        var fade = locked ? 0.5f : 1f;
        if (_contract.Story != null)
        {
            var r = radius * 0.92f;
            var points = new[] { middle + new Vector2(0, -r), middle + new Vector2(r, 0), middle + new Vector2(0, r), middle + new Vector2(-r, 0) };
            var fill = taken ? WGContractTheme.Amber : Color.FromHex("#12151b");
            var diamond = new[]
            {
                new DrawVertexUV2DColor(points[0], Vector2.Zero, WGContractTheme.Lit(fill.WithAlpha(fade))),
                new DrawVertexUV2DColor(points[1], Vector2.Zero, WGContractTheme.Lit(fill.WithAlpha(fade))),
                new DrawVertexUV2DColor(points[3], Vector2.Zero, WGContractTheme.Lit(fill.WithAlpha(fade))),
                new DrawVertexUV2DColor(points[2], Vector2.Zero, WGContractTheme.Lit(fill.WithAlpha(fade))),
            };
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, diamond);
            for (var i = 0; i < 4; i++)
            {
                WGContractKeyIcon.Thick(handle, points[i], points[(i + 1) % 4], color.WithAlpha(fade), 2f * UIScale);
            }
        }
        else
        {
            handle.DrawCircle(middle, radius, WGContractTheme.Shape(taken ? WGContractTheme.Amber : Color.FromHex("#1a1e26").WithAlpha(fade)));
            WGContractKeyIcon.Ring(handle, middle, radius - 1f * UIScale, color.WithAlpha(fade), 2f * UIScale, locked ? 0.5f : 0f,
                locked ? 12 : 36);
        }

        var number = _contract.Category == WGContractCategory.Errand ? "0" : _contract.Tier.ToString(CultureInfo.InvariantCulture);
        Centred(handle, number, WGContractTheme.Display(10), (taken ? Color.FromHex("#160c05") : WGContractTheme.White).WithAlpha(fade), middle);
    }

    private void Centred(DrawingHandleScreen handle, string text, Font font, Color color, Vector2 middle)
    {
        var dims = handle.GetDimensions(font, text, UIScale);
        handle.DrawString(font, middle - dims / 2f, text, UIScale, WGContractTheme.Lit(color));
    }
}
