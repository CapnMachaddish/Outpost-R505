using System.Numerics;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceProtogen.UI;

/// <summary>A custom body with a visor, for showing the visor on it.</summary>
public sealed class WGVisorBody
{
    /// <summary>The visor with a face its player made, which lies over parts in the color of the eyes.</summary>
    public readonly WGVisorCut Own;

    /// <summary>The visor as its part is drawn.</summary>
    public readonly WGVisorCut Plain;

    public readonly int Canvas;

    /// <summary>All of the body, as it stands, as one sheet.</summary>
    public readonly byte[] Sheet;

    private WGVisorBody(WGVisorCut own, WGVisorCut plain, int canvas, byte[] sheet)
    {
        Own = own;
        Plain = plain;
        Canvas = canvas;
        Sheet = sheet;
    }

    /// <summary>A body in its wearer's colors, or null for one that shows no visor.</summary>
    public static WGVisorBody? Of(BodyRigData? rig, Color skin, Color eyes)
    {
        if (rig == null || WGVisorParts.Find(rig) < 0)
            return null;

        var tinted = BodyRigRules.Tint(rig, skin, eyes);
        var showing = BodyRigRules.Showing(tinted, BodyRigRules.AllPresent(tinted));
        if (WGVisorCut.Of(tinted, showing, null, true) is not { } own || WGVisorCut.Of(tinted, showing, null, false) is not { } plain)
            return null;

        var sheet = new byte[BodyRigRules.SheetBytes(tinted.Canvas)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            foreach (var depth in Enum.GetValues<BodyRigDepth>())
            {
                BodyRigBaker.Composite(tinted, BodyRigBaker.Ordered(tinted, showing, f, depth), f, sheet);
            }
        }

        return new WGVisorBody(own, plain, tinted.Canvas, sheet);
    }
}

/// <summary>
/// The visor on the head or on a custom body, large, from the front and both sides. It blinks and moves as it will in play.
/// </summary>
public sealed partial class WGVisorView : Control
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    // Facings in the order they are drawn, so the front is in the middle.
    private static readonly int[] Facings = { WGVisorScreen.East, WGVisorScreen.South, WGVisorScreen.West };

    /// <summary>The height of an own head shown, in half pixels of the body. What is under it is left out.</summary>
    private const int HeadRows = 24;

    /// <summary>How much of a custom body is shown around its visor, in pixels of the body.</summary>
    private const int Around = 5;

    private const int Gap = 2;

    private WGVisorHeadPrototype? _head;
    private WGVisorPicture? _picture;
    private WGVisorBody? _body;
    private Color _skin = Color.White;

    public WGVisorView()
    {
        IoCManager.InjectDependencies(this);
        // It is drawn as large as its width allows, and needs four pixels for each of its own.
        MinSize = new Vector2((WGVisorScreen.HeadSize + Gap) * Facings.Length * 4, HeadRows * 5);
    }

    /// <summary>Shows a visor in a mood, or what is under it without one.</summary>
    /// <param name="head">The head of the species it is on, or null for one that can't have it.</param>
    /// <param name="body">The custom body it is on instead, or null.</param>
    public void Show(WGVisorDesign? design, WGVisorMoodPrototype mood, Color skin, WGVisorHeadPrototype? head, WGVisorBody? body)
    {
        _head = head;
        _skin = skin;
        _body = body;
        var still = _cfg.GetCVar(CCVars.ReducedMotion);
        if (body != null)
        {
            _picture = design == null
                ? WGVisorRaster.DrawArt(body.Plain, mood)
                : WGVisorRaster.Draw(design, mood, body.Own.Screen, _prototypes, still);
            return;
        }

        _picture = design != null && _head != null && _prototypes.TryIndex<WGVisorOutlinePrototype>(design.Outline, out var outline)
            ? WGVisorRaster.Draw(design, mood, WGVisorScreen.OnHead(design, _head, outline), _prototypes, still)
            : null;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_head == null && _body == null)
            return;

        // All in half pixels of the body, the finest a visor is drawn in.
        var width = _body == null ? WGVisorScreen.HeadSize : (_body.Own.Span + Around * 2) * 2;
        var height = _body == null ? HeadRows : width;
        var across = (width + Gap) * Facings.Length - Gap;
        // A custom body can be larger than there is room for.
        var pixel = MathF.Min((float) PixelWidth / across, (float) PixelHeight / height);
        if (pixel >= 1f)
            pixel = MathF.Floor(pixel);

        var corner = new Vector2((PixelWidth - across * pixel) / 2, (PixelHeight - height * pixel) / 2).Rounded();
        var frame = _picture == null ? 0 : Frame(_picture);
        for (var i = 0; i < Facings.Length; i++)
        {
            var origin = corner + new Vector2(i * (width + Gap) * pixel, 0);
            var facing = Facings[i];
            if (_body is { } body)
            {
                var from = body.Own.Corner - new Vector2i(Around, Around);
                DrawSheet(handle, origin, pixel, body.Sheet, body.Canvas, facing, 2, from, width / 2);
                origin += new Vector2(Around * 2, Around * 2) * pixel;
            }
            else
            {
                DrawHead(handle, origin, pixel, facing, _head!);
            }

            if (_picture == null)
                continue;

            // One made of a part's own art has the same square as the other.
            var step = _body == null ? 1 : 2 / _body.Own.Detail;
            DrawSheet(handle, origin, pixel, _picture.Lit[frame], _picture.Size, facing, step, Vector2i.Zero, _picture.Size);
            DrawSheet(handle, origin, pixel, _picture.Glow[frame], _picture.Size, facing, step, Vector2i.Zero, _picture.Size);
        }
    }

    private int Frame(WGVisorPicture picture)
    {
        var length = 0f;
        foreach (var delay in picture.Delays)
        {
            length += delay;
        }

        var time = (float) (_timing.RealTime.TotalSeconds % length);
        for (var i = 0; i < picture.Delays.Count; i++)
        {
            time -= picture.Delays[i];
            if (time < 0f)
                return i;
        }

        return 0;
    }

    private void DrawHead(DrawingHandleScreen handle, Vector2 origin, float pixel, int facing, WGVisorHeadPrototype head)
    {
        var rows = facing == WGVisorScreen.South ? head.Front : head.Side;
        for (var y = 0; y < rows.Count && y * 2 < HeadRows; y++)
        {
            for (var x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][facing == WGVisorScreen.West ? rows[y].Length - 1 - x : x] != '#')
                    continue;

                // Darker towards the bottom, so it reads as round.
                var shade = 0.6f - 0.03f * y;
                handle.DrawRect(Box(origin, pixel, x * 2, y * 2, 2), new Color(_skin.R * shade, _skin.G * shade, _skin.B * shade));
            }
        }
    }

    /// <summary>Draws a square of one facing of a sheet, a rectangle for each of its pixels.</summary>
    /// <param name="step">How large one of its pixels is, in half pixels of the body.</param>
    private static void DrawSheet(
        DrawingHandleScreen handle,
        Vector2 origin,
        float pixel,
        byte[] sheet,
        int canvas,
        int facing,
        int step,
        Vector2i from,
        int size)
    {
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var atX = x + from.X;
                var atY = y + from.Y;
                if (atX < 0 || atY < 0 || atX >= canvas || atY >= canvas)
                    continue;

                var index = BodyRigRules.PixelIndex(canvas, facing, atX, atY);
                if (sheet[index + 3] > 0)
                {
                    handle.DrawRect(Box(origin, pixel, x * step, y * step, step),
                        new Color(sheet[index], sheet[index + 1], sheet[index + 2], sheet[index + 3]));
                }
            }
        }
    }

    private static UIBox2 Box(Vector2 origin, float pixel, int x, int y, int size)
    {
        return UIBox2.FromDimensions(origin + new Vector2(x, y) * pixel, new Vector2(size * pixel, size * pixel));
    }
}

/// <summary>A button that shows a glyph or an outline as pixels.</summary>
public sealed class WGVisorShapeButton : Control
{
    private readonly List<string> _rows;

    /// <summary>Whether it is the one in use.</summary>
    public bool Picked;

    public Action? OnPicked;

    public WGVisorShapeButton(List<string> rows, string name)
    {
        _rows = rows;
        ToolTip = name;
        MouseFilter = MouseFilterMode.Stop;
        SetSize = new Vector2(34, 34);
    }

    /// <summary>The rows of an outline as the front of a visor has them.</summary>
    public static List<string> RowsOf(WGVisorOutlinePrototype outline)
    {
        const int width = 14, height = 12;
        var rows = new List<string>();
        for (var y = 0; y < height; y++)
        {
            var row = new char[width];
            for (var x = 0; x < width; x++)
            {
                row[x] = WGVisorScreen.InOutline(outline, (x + 0.5f) * 2 / width - 1f, (y + 0.5f) * 2 / height - 1f, 0) ? '#' : '.';
            }

            rows.Add(new string(row));
        }

        return rows;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        UserInterfaceManager.ClickSound();
        OnPicked?.Invoke();
        args.Handle();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var hovered = UserInterfaceManager.CurrentlyHovered == this;
        handle.DrawRect(PixelSizeBox, Picked ? Color.FromHex("#2f5b63") : hovered ? Color.FromHex("#3a3f48") : Color.FromHex("#23262c"));
        if (_rows.Count == 0)
        {
            handle.DrawLine(new Vector2(PixelWidth * 0.3f, PixelHeight * 0.7f), new Vector2(PixelWidth * 0.7f, PixelHeight * 0.3f), Color.Gray);
            return;
        }

        var width = _rows[0].Length;
        var pixel = Math.Max(1, Math.Min((PixelWidth - 6) / width, Math.Min((PixelHeight - 6) / _rows.Count, (int) (5 * UIScale))));
        var corner = new Vector2((PixelWidth - width * pixel) / 2, (PixelHeight - _rows.Count * pixel) / 2);
        for (var y = 0; y < _rows.Count; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (_rows[y][x] == '#')
                    handle.DrawRect(UIBox2.FromDimensions(corner + new Vector2(x, y) * pixel, new Vector2(pixel, pixel)), Picked ? Color.White : Color.LightGray);
            }
        }
    }
}
