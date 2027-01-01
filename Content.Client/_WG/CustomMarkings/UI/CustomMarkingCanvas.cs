using System.Linq;
using System.Numerics;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.Input;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.CustomMarkings.UI;

/// <summary>
/// One facing of a custom marking, drawn large over a body. The body is the layers of a doll, drawn here one by
/// one so the art sits at the depth its placement gives it, exactly as it will in a round.
/// </summary>
public sealed partial class CustomMarkingCanvas : Control
{
    private const int Frame = CustomMarkingRules.FrameSize;

    private static readonly Color Backdrop = Color.FromHex("#2A2D33");
    private static readonly Color BackdropAlt = Color.FromHex("#33373F");
    private static readonly Color GridLine = Color.White.WithAlpha(0.07f);
    private static readonly Color HoverLine = Color.White.WithAlpha(0.9f);
    private static readonly Color OutOfReach = Color.Black.WithAlpha(0.6f);
    private static readonly Color ReachEdge = Color.FromHex("#FFC53D");
    private static readonly Color ErasedTint = Color.FromHex("#FF5A5A").WithAlpha(0.3f);
    private static readonly Color ErasedEdge = Color.FromHex("#FF5A5A").WithAlpha(0.9f);
    private static readonly Color GlowDark = Color.Black.WithAlpha(0.4f);
    private static readonly Color GlowEdge = Color.FromHex("#FFE066").WithAlpha(0.9f);
    private static readonly Color MirrorHoverLine = Color.White.WithAlpha(0.45f);
    private static readonly Color MirrorGuide = Color.FromHex("#4FD3FF").WithAlpha(0.8f);
    private static readonly Color MirrorColumn = Color.FromHex("#4FD3FF").WithAlpha(0.14f);

    /// <summary>How strongly the frame before is shown under the one being drawn.</summary>
    private const float OnionAlpha = 0.3f;

    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly CustomMarkingSystem _system;
    private readonly HashSet<int> _erasable = new();
    private readonly HashSet<int> _hair = new();
    private readonly CustomMarkingShaderBrush _shaders = new();
    private CustomMarkingEraseBrush? _brush;
    private EntityUid? _erasableBody;
    private int _erasableLayers;
    private EntityUid? _hairBody;
    private int _hairLayers;
    private bool _drawing;
    private bool _erasing;
    private bool _alt;
    private bool _shift;
    private bool _ctrl;
    private Vector2? _panned;

    public CustomMarkingArt? Art;

    /// <summary>Which frame of <see cref="Art"/> is shown.</summary>
    public int ArtFrame;

    /// <summary>Whether the frame before <see cref="ArtFrame"/> shows faintly under it, to line up a movement.</summary>
    public bool OnionSkin;

    /// <summary>Finished art, drawn from its sprite in place of <see cref="Art"/>, frame after frame if it is animated.</summary>
    public RSI.State? ArtState;

    /// <summary>Which facing is shown and drawn on: an index into the RSI's direction order.</summary>
    public int Facing;

    /// <summary>How many art pixels the canvas spans: those of <see cref="Art"/>, or of <see cref="ArtState"/>'s frames.</summary>
    public new int Size => Art?.Size ?? (ArtState is { } state ? state.GetFrame(RsiDirection.South, 0).Size.X : Frame);

    /// <summary>The doll whose layers are drawn as the body, if any.</summary>
    public EntityUid? Body;

    public CustomMarkingPlacement Placement;

    public bool ShowGrid;

    /// <summary>
    /// The pixels of the body that are erased, as a <see cref="CustomMarkingErase"/> mask: the body is drawn
    /// without them. Null erases nothing.
    /// </summary>
    public byte[]? Erase;

    /// <summary>Whether to mark the pixels <see cref="Art"/> erases, for the tool that changes them.</summary>
    public bool ShowErase;

    /// <summary>
    /// Whether to show what glows, for the tool that changes it: everything is darkened as in the dark, except the
    /// glowing pixels of the frame shown, which are outlined.
    /// </summary>
    public bool ShowGlow;

    /// <summary>
    /// Whether to leave the body's hair and facial hair undrawn, to show what is under them. Only the picture
    /// changes: the body still has its hair, and what can be drawn on is the same.
    /// </summary>
    public bool HideHair;

    /// <summary>
    /// Which body part owns each pixel on the body shown, as <see cref="CustomMarkingSections"/> maps it. Pixels
    /// no part owns are out of a marking's reach and are darkened, along with any art lying there.
    /// </summary>
    public byte[]? Sections;

    /// <summary>
    /// Where the mirror stands while drawing is mirrored, as <see cref="CustomMarkingSketch.MirrorAxis"/> gives it.
    /// Shows its line and the pixel across from the cursor.
    /// </summary>
    public int? MirrorAxis;

    /// <summary>
    /// Draws what is shown in place of <see cref="Body"/>, given the size of a pixel and what draws the art: for
    /// the character studio, where the art may be one part among a body's others.
    /// </summary>
    public Action<DrawingHandleScreen, float, Action>? DrawStack;

    /// <summary>Draws over the canvas, given the size of a pixel.</summary>
    public Action<DrawingHandleScreen, float>? Overlay;

    /// <summary>What the art is multiplied by when drawn, as a part that takes the skin colour is.</summary>
    public Color ArtTint = Color.White;

    /// <summary>How many pixels across the brush is, as <see cref="CustomMarkingSketch.Brush"/>; its tip is outlined at the cursor.</summary>
    public int Brush = 1;

    /// <summary>The pixel under the cursor, outlined when the canvas takes input.</summary>
    public Vector2i? Hover { get; private set; }

    /// <summary>Raised for each pixel the cursor is pressed on or dragged to.</summary>
    public event Action<CustomMarkingStroke>? Stroke;

    public event Action? StrokeEnded;

    /// <summary>Raised with how far, in screen pixels, the mouse was moved with its middle button held.</summary>
    public event Action<Vector2>? Panned;

    /// <param name="scale">Size of one art pixel. Zero for a canvas that only shows.</param>
    public CustomMarkingCanvas(int scale, bool interactive)
    {
        IoCManager.InjectDependencies(this);
        _system = _entMan.System<CustomMarkingSystem>();

        MinSize = new Vector2(Frame * scale, Frame * scale);
        HorizontalAlignment = HAlignment.Center;
        VerticalAlignment = VAlignment.Center;
        // One that only shows takes no clicks, so a button it sits in gets them.
        MouseFilter = interactive ? MouseFilterMode.Stop : MouseFilterMode.Ignore;
        RectClipContent = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var cell = PixelSize.X / (float) Size;

        // A checkerboard of four-pixel squares shows through wherever nothing is drawn.
        handle.DrawRect(PixelSizeBox, Backdrop);
        for (var y = 0; y < Size; y += 4)
        {
            for (var x = y % 8; x < Size; x += 8)
            {
                handle.DrawRect(Cells(x, y, 4, cell), BackdropAlt);
            }
        }

        if (DrawStack is { } stack)
        {
            stack(handle, cell, () => DrawArt(handle, cell));
        }
        else if (Body is { } body && _entMan.TryGetComponent(body, out SpriteComponent? sprite))
        {
            var depth = _system.GetLayerIndex((body, sprite), Placement) ?? int.MaxValue;
            var brush = EraseBrush(body, sprite);
            var left = LeftOut(body, sprite);
            var origin = _system.CanvasOffset(body, Size);
            var hair = _system.HairPlace(body, Placement, Size, Facing);
            var shaders = ShadersFor(body, sprite);
            var from = 0;
            Func<int, int, bool>? shown = null;
            // What lies on the feet and legs is under socks, as on a body in a round.
            if (_system.GetLegsIndex((body, sprite), Placement) is { } under && under < depth
                && _system.LegsOf((body, sprite), Placement, Size) is { } legs)
            {
                DrawBody(handle, sprite, Facing, 0, under, PixelSize, shaders, brush, _erasable, left, Size, origin, hair);
                DrawArt(handle, cell, (x, y) => legs(Facing, x, y));
                from = under;
                shown = (x, y) => !legs(Facing, x, y);
            }
            else if (ArtState != null && _system.IsTrimmed(body, Placement)
                     && _system.GetSections((body, sprite), Placement, Size) is { } trimmed)
            {
                // Finished art shows as it is worn. Art being drawn stays whole, with what is cut darkened.
                shown = (x, y) => InReach(trimmed, x, y);
            }

            DrawBody(handle, sprite, Facing, from, depth, PixelSize, shaders, brush, _erasable, left, Size, origin, hair);
            DrawArt(handle, cell, shown);
            DrawBody(handle, sprite, Facing, depth, int.MaxValue, PixelSize, shaders, brush, _erasable, left, Size, origin, hair);
        }
        else
        {
            DrawArt(handle, cell);
        }

        if (ShowGlow && Art is { } glowing)
            DrawGlowing(handle, glowing, cell);

        if (ShowErase && Art is { } marked)
            DrawErased(handle, marked, cell);

        if (Sections is { } sections)
        {
            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                {
                    if (!InReach(sections, x, y))
                        handle.DrawRect(Cells(x, y, 1, cell), OutOfReach);
                }
            }

            // On the canvas that is drawn on, a line runs along the edge of what is in reach.
            if (MouseFilter == MouseFilterMode.Stop)
                DrawReachEdge(handle, sections, cell);
        }

        if (ShowGrid)
        {
            for (var i = 1; i < Size; i++)
            {
                var at = MathF.Round(i * cell);
                handle.DrawLine(new Vector2(at, 0), new Vector2(at, PixelSize.Y), GridLine);
                handle.DrawLine(new Vector2(0, at), new Vector2(PixelSize.X, at), GridLine);
            }
        }

        if (MirrorAxis is { } axis)
        {
            // On a column when the axis is even: that column is tinted, with the line down its middle.
            if (axis % 2 == 0)
            {
                var column = Cells(axis / 2, 0, 1, cell);
                handle.DrawRect(new UIBox2(column.Left, 0, column.Right, PixelSize.Y), MirrorColumn);
            }

            var middle = MathF.Round((axis + 1) / 2f * cell);
            handle.DrawRect(new UIBox2(middle - 1, 0, middle + 1, PixelSize.Y), MirrorGuide);
        }

        Overlay?.Invoke(handle, cell);
        if (Hover is not { } hover)
            return;

        DrawTip(handle, hover.X, hover.Y, cell, HoverLine, false);
        if (MirrorAxis is { } mirror && CustomMarkingArt.InFrame(mirror - hover.X, hover.Y, Size))
            DrawTip(handle, mirror - hover.X, hover.Y, cell, MirrorHoverLine, true);
    }

    /// <summary>
    /// Outlines the pixels the brush covers about one: only the outer edges, so the outline is its shape and not a
    /// grid. Where it is mirrored it is turned left for right.
    /// </summary>
    private void DrawTip(DrawingHandleScreen handle, int x, int y, float cell, Color colour, bool mirrored)
    {
        foreach (var offset in CustomMarkingSketch.Tip(Brush))
        {
            var box = Cells(x + (mirrored ? -offset.X : offset.X), y + offset.Y, 1, cell);
            var (left, right) = mirrored ? (box.Right, box.Left) : (box.Left, box.Right);
            if (!CustomMarkingSketch.InTip(Brush, offset.X - 1, offset.Y))
                handle.DrawLine(new Vector2(left, box.Top), new Vector2(left, box.Bottom), colour);
            if (!CustomMarkingSketch.InTip(Brush, offset.X + 1, offset.Y))
                handle.DrawLine(new Vector2(right, box.Top), new Vector2(right, box.Bottom), colour);
            if (!CustomMarkingSketch.InTip(Brush, offset.X, offset.Y - 1))
                handle.DrawLine(box.TopLeft, box.TopRight, colour);
            if (!CustomMarkingSketch.InTip(Brush, offset.X, offset.Y + 1))
                handle.DrawLine(box.BottomLeft, box.BottomRight, colour);
        }
    }

    /// <summary>What to draw a body's reshaped layers with in the facing shown.</summary>
    internal CustomMarkingShaderBrush ShadersFor(EntityUid body, SpriteComponent sprite)
    {
        _shaders.Set(_system, (body, sprite), Facing);
        return _shaders;
    }

    /// <summary>
    /// What to draw the body with so the erased pixels of the facing shown are left out, or null when none are.
    /// Also lists in <see cref="_erasable"/> which of the body's layers erasing applies to.
    /// </summary>
    private CustomMarkingEraseBrush? EraseBrush(EntityUid body, SpriteComponent sprite)
    {
        // Erase masks are ignored on a custom body.
        if (Erase == null || _system.RigOf(body) != null)
            return null;

        _brush ??= new CustomMarkingEraseBrush();
        if (!_brush.Set(Erase, Facing, Size))
            return null;

        // A doll gains layers as its markings' art arrives, which moves the others.
        var layers = sprite.AllLayers.Count();
        if (_erasableBody != body || _erasableLayers != layers)
        {
            _system.GetErasable((body, sprite), _erasable);
            _erasableBody = body;
            _erasableLayers = layers;
        }

        return _brush;
    }

    /// <summary>The layers of the body that are not drawn: its hair, while that is hidden. Null when all are.</summary>
    private HashSet<int>? LeftOut(EntityUid body, SpriteComponent sprite)
    {
        if (!HideHair)
            return null;

        var layers = sprite.AllLayers.Count();
        if (_hairBody != body || _hairLayers != layers)
        {
            _system.GetHairLayers((body, sprite), _hair);
            _hairBody = body;
            _hairLayers = layers;
        }

        return _hair;
    }

    private bool InReach(byte[] sections, int x, int y)
    {
        return CustomMarkingArt.InFrame(x, y, Size) && sections.Length == CustomMarkingSections.SizeFor(Size)
            && sections[CustomMarkingSections.Index(Facing, x, y, Size)] != CustomMarkingSections.None;
    }

    /// <summary>Draws each side of a pixel in reach that faces one out of reach, which together outline the reach.</summary>
    private void DrawReachEdge(DrawingHandleScreen handle, byte[] sections, float cell)
    {
        var thick = MathF.Max(1f, MathF.Round(UIScale * 1.5f));
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if (!InReach(sections, x, y))
                    continue;

                var box = Cells(x, y, 1, cell);
                if (!InReach(sections, x - 1, y))
                    handle.DrawRect(new UIBox2(box.Left - thick, box.Top, box.Left, box.Bottom), ReachEdge);

                if (!InReach(sections, x + 1, y))
                    handle.DrawRect(new UIBox2(box.Right, box.Top, box.Right + thick, box.Bottom), ReachEdge);

                if (!InReach(sections, x, y - 1))
                    handle.DrawRect(new UIBox2(box.Left - thick, box.Top - thick, box.Right + thick, box.Top), ReachEdge);

                if (!InReach(sections, x, y + 1))
                    handle.DrawRect(new UIBox2(box.Left - thick, box.Bottom, box.Right + thick, box.Bottom + thick), ReachEdge);
            }
        }
    }

    /// <summary>Tints and boxes each pixel the art erases from the body, so they can be told from bare canvas.</summary>
    private void DrawErased(DrawingHandleScreen handle, CustomMarkingArt art, float cell)
    {
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if (!art.IsErased(Facing, x, y))
                    continue;

                var box = Cells(x, y, 1, cell);
                handle.DrawRect(box, ErasedTint);
                if (MouseFilter == MouseFilterMode.Stop)
                    handle.DrawRect(new UIBox2(box.Left + 1, box.Top + 1, box.Right - 1, box.Bottom - 1), ErasedEdge, false);
            }
        }
    }

    /// <summary>Darkens the canvas as in the dark, then draws the glowing pixels of the frame shown over it, outlined.</summary>
    private void DrawGlowing(DrawingHandleScreen handle, CustomMarkingArt art, float cell)
    {
        handle.DrawRect(PixelSizeBox, GlowDark);
        var frame = Math.Clamp(ArtFrame, 0, art.Frames - 1);
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if (!art.IsGlowing(frame, Facing, x, y))
                    continue;

                var box = Cells(x, y, 1, cell);
                handle.DrawRect(box, CustomMarkingArt.ToColor(art.GetPixel(frame, Facing, x, y)));
                if (MouseFilter == MouseFilterMode.Stop)
                    handle.DrawRect(new UIBox2(box.Left + 1, box.Top + 1, box.Right - 1, box.Bottom - 1), GlowEdge, false);
            }
        }
    }

    /// <param name="shown">Which pixels to draw, or null for all.</param>
    private void DrawArt(DrawingHandleScreen handle, float cell, Func<int, int, bool>? shown = null)
    {
        if (ArtState is { } state)
        {
            var texture = state.GetFrame((RsiDirection) Facing, FrameNow(state));
            if (shown == null)
            {
                handle.DrawTextureRect(texture, Cells(0, 0, Size, cell));
                return;
            }

            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                {
                    if (shown(x, y))
                        handle.DrawTextureRectRegion(texture, Cells(x, y, 1, cell), UIBox2.FromDimensions(x, y, 1, 1));
                }
            }

            return;
        }

        if (Art == null)
            return;

        var frame = Math.Clamp(ArtFrame, 0, Art.Frames - 1);
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var pixel = Art.GetPixel(frame, Facing, x, y);
                if (pixel.A != 0 && shown?.Invoke(x, y) != false)
                    handle.DrawRect(Cells(x, y, 1, cell), CustomMarkingArt.ToColor(pixel) * ArtTint);
            }
        }

        if (!OnionSkin || Art.Frames < 2)
            return;

        // Drawn over the frame, where the two differ, so it still shows on a frame with no gaps.
        var before = (frame + Art.Frames - 1) % Art.Frames;
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var pixel = Art.GetPixel(before, Facing, x, y);
                if (pixel.A == 0 || pixel == Art.GetPixel(frame, Facing, x, y) || shown?.Invoke(x, y) == false)
                    continue;

                var color = CustomMarkingArt.ToColor(pixel);
                handle.DrawRect(Cells(x, y, 1, cell), color.WithAlpha(color.A * OnionAlpha));
            }
        }
    }

    /// <summary>The frame of an animated sprite to show now, as a sprite in a round would run through them.</summary>
    private int FrameNow(RSI.State state)
    {
        if (!state.IsAnimated || state.TotalDelay <= 0)
            return 0;

        // Not its AnimationLength: that is still the one of the blank state it was made from.
        var time = (float) (_timing.RealTime.TotalSeconds % state.TotalDelay);
        for (var frame = 0; frame < state.DelayCount; frame++)
        {
            time -= state.GetDelay(frame);
            if (time < 0)
                return frame;
        }

        return state.DelayCount - 1;
    }

    /// <summary>
    /// Draws a doll's layers from one index up to another, each as its frame for a facing, with the frame scaled to
    /// <paramref name="size"/>. <see cref="CustomMarkingBodySampler"/> draws through this too, so what the colour
    /// picker reads is what the canvas shows.
    /// </summary>
    /// <param name="shaders">What to draw reshaped layers with, set to the same sprite and facing.</param>
    /// <param name="erase">What to draw erased layers with, or null to draw every layer whole.</param>
    /// <param name="erasable">The indices of the layers erasing applies to.</param>
    /// <param name="leftOut">The indices of layers not to draw at all.</param>
    /// <param name="canvas">How many art pixels <paramref name="size"/> spans.</param>
    /// <param name="origin">Where the middle of the canvas is from the entity's position, as a layer offset.</param>
    /// <param name="hair">Where the hair anchor takes the art. The body is drawn as it lies from there, so the art stays upright.</param>
    internal static void DrawBody(
        DrawingHandleScreen handle,
        SpriteComponent sprite,
        int facing,
        int from,
        int to,
        Vector2 size,
        CustomMarkingShaderBrush shaders,
        CustomMarkingEraseBrush? erase = null,
        HashSet<int>? erasable = null,
        HashSet<int>? leftOut = null,
        int canvas = Frame,
        Vector2 origin = default,
        BodyRigPlace hair = default)
    {
        var cell = size.X / canvas;
        var index = -1;
        var before = handle.GetTransform();
        if (hair.Move != Vector2i.Zero || hair.Turn != 0 || hair.Flip)
        {
            handle.SetTransform(Matrix3x2.CreateTranslation(-size / 2f - (Vector2) hair.Move * cell)
                * Matrix3Helpers.CreateTransform(Vector2.Zero, -Angle.FromDegrees(hair.Turn))
                * Matrix3x2.CreateScale(hair.Flip ? -1 : 1, 1)
                * Matrix3x2.CreateTranslation(size / 2f)
                * before);
        }

        foreach (var spriteLayer in sprite.AllLayers)
        {
            index++;
            if (index < from || index >= to
                || leftOut != null && leftOut.Contains(index)
                || spriteLayer is not SpriteComponent.Layer { Visible: true, Blank: false, CopyToShaderParameters: null } layer)
                continue;

            if (CustomMarkingSystem.FrameOf(layer, facing) is not { } texture)
                continue;

            var drawn = texture.Size * Vector2.Abs(layer.Scale) * cell;
            var offset = layer.Offset - origin;
            var centre = size / 2f + new Vector2(offset.X, -offset.Y) * EyeManager.PixelsPerMeter * cell;
            var shader = erase != null && erasable != null && erasable.Contains(index) ? erase.For(texture.Size) : shaders.For(index);
            if (shader != null)
                handle.UseShader(shader);

            DrawTurned(handle, texture, UIBox2.FromDimensions(centre - drawn / 2f, drawn), -layer.Rotation, layer.Color * sprite.Color, layer.Scale.X < 0);
            if (shader != null)
                handle.UseShader(null);
        }

        handle.SetTransform(before);
    }

    /// <summary>Draws a texture in a box, flipped left to right if wanted and then turned clockwise about its middle.</summary>
    internal static void DrawTurned(DrawingHandleScreen handle, Texture texture, UIBox2 box, Angle turn, Color color, bool flip = false)
    {
        if (turn == Angle.Zero && !flip)
        {
            handle.DrawTextureRect(texture, box, color);
            return;
        }

        var before = handle.GetTransform();
        handle.SetTransform(Matrix3x2.CreateScale(flip ? -1 : 1, 1) * Matrix3Helpers.CreateTransform(box.Center, turn) * before);
        handle.DrawTextureRect(texture, UIBox2.FromDimensions(-box.Size / 2, box.Size), color);
        handle.SetTransform(before);
    }

    /// <summary>The screen box of a square of art pixels, with edges rounded so neighbours never leave a seam.</summary>
    internal static UIBox2 Cells(int x, int y, int span, float cell)
    {
        return new UIBox2(MathF.Round(x * cell), MathF.Round(y * cell), MathF.Round((x + span) * cell), MathF.Round((y + span) * cell));
    }

    private Vector2i PixelAt(Vector2 position)
    {
        var cell = PixelSize.X / (float) Size;
        return new Vector2i((int) MathF.Floor(position.X / cell), (int) MathF.Floor(position.Y / cell));
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        var erase = args.Function == EngineKeyFunctions.UIRightClick;
        if (MouseFilter != MouseFilterMode.Stop || args.Function != EngineKeyFunctions.UIClick && !erase)
            return;

        _drawing = true;
        _erasing = erase;
        _alt = _input.IsKeyDown(Keyboard.Key.Alt);
        _shift = _input.IsKeyDown(Keyboard.Key.Shift);
        _ctrl = _input.IsKeyDown(Keyboard.Key.Control);
        Stroke?.Invoke(new CustomMarkingStroke(PixelAt(args.RelativePixelPosition), erase, true, _alt, _shift, _ctrl));
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (!_drawing || args.Function != (_erasing ? EngineKeyFunctions.UIRightClick : EngineKeyFunctions.UIClick))
            return;

        _drawing = false;
        StrokeEnded?.Invoke();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        // Read off the key: which of the functions bound to the middle button gets here depends on where one is.
        var at = args.GlobalPixelPosition.Position;
        var panning = !_drawing && _input.IsKeyDown(Keyboard.Key.MouseMiddle);
        if (panning && _panned is { } from)
            Panned?.Invoke(at - from);

        _panned = panning ? at : null;

        var pixel = PixelAt(args.RelativePixelPosition);
        Hover = MouseFilter == MouseFilterMode.Stop && CustomMarkingArt.InFrame(pixel.X, pixel.Y, Size) ? pixel : null;
        if (_drawing)
            Stroke?.Invoke(new CustomMarkingStroke(pixel, _erasing, false, _alt, _shift, _ctrl));
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        Hover = null;
        _panned = null;
    }

    /// <summary>What was made to draw erased and reshaped layers goes when the canvas leaves the screen; it is made again if needed.</summary>
    protected override void ExitedTree()
    {
        base.ExitedTree();
        _brush?.Dispose();
        _brush = null;
        _shaders.Dispose();
    }
}

/// <summary>One step of a stroke on the canvas.</summary>
/// <param name="Erase">Whether the erase button is the one held.</param>
/// <param name="Start">Whether this press started the stroke.</param>
/// <param name="Alt">Whether Alt was held when the stroke started.</param>
/// <param name="Shift">Whether Shift was held when the stroke started.</param>
/// <param name="Ctrl">Whether Ctrl was held when the stroke started.</param>
public readonly record struct CustomMarkingStroke(Vector2i Pixel, bool Erase, bool Start, bool Alt, bool Shift, bool Ctrl = false);
