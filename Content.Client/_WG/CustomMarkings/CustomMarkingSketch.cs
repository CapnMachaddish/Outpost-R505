using System.Linq;
using Content.Shared._WG.CustomMarkings;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.CustomMarkings;

/// <summary>A marking open in the editor: its art, and the steps that can be undone and redone.</summary>
public sealed class CustomMarkingSketch
{
    public const int MaxSteps = 64;

    /// <summary>Farther from the facing than any cursor gets while drawing on it.</summary>
    private const int MaxReach = 4096;

    public readonly CustomMarkingArt Art;

    private readonly List<CustomMarkingArt> _undo = new();
    private readonly List<CustomMarkingArt> _redo = new();
    private bool _open;

    public CustomMarkingSketch(CustomMarkingArt art)
    {
        Art = art.Clone();
        SideAxis = Art.Size - 1;
    }

    /// <summary>
    /// Where the mirror stands on the standard body, whose front and back are an odd number of pixels wide: on
    /// column 15, their middle one.
    /// </summary>
    public const int DefaultMirrorAxis = 30;

    /// <summary>
    /// Whether drawing is mirrored across a vertical line through the body's middle, so what goes on one side goes
    /// on the other too.
    /// </summary>
    public bool Mirror;

    /// <summary>
    /// Where the mirror stands, as the sum of any two columns that mirror each other. Even when it stands on a
    /// column, which then mirrors to itself; odd when it stands between two.
    /// </summary>
    public int MirrorAxis = DefaultMirrorAxis;

    /// <summary>
    /// Whether drawing on one side view draws on the other too, flipped, as the two see the body from either side.
    /// </summary>
    public bool SideMirror;

    /// <summary>What the two side views mirror each other about, as <see cref="MirrorAxis"/> is given.</summary>
    public int SideAxis;

    /// <summary>
    /// Where drawing may add to the art, by facing, x and y: the body shown and the margin around it. Null allows
    /// the whole facing. Erasing reaches everywhere, as art drawn for another body can lie out of reach of this one.
    /// </summary>
    public Func<int, int, int, bool>? Allowed;

    /// <summary>The largest brush, in pixels across.</summary>
    public const int MaxBrush = 8;

    /// <summary>How many pixels across a stroke draws, erases or makes glow: a round tip, square up to 3.</summary>
    public int Brush = 1;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Opens a step: everything drawn until <see cref="End"/> is undone together.</summary>
    public void Begin()
    {
        if (_open)
            return;

        _open = true;
        _undo.Add(Art.Clone());
        if (_undo.Count > MaxSteps)
            _undo.RemoveAt(0);
    }

    /// <summary>Closes the open step, dropping it if nothing changed. Does nothing when no step is open.</summary>
    public void End()
    {
        if (!_open)
            return;

        _open = false;
        if (_undo[^1].Same(Art))
            _undo.RemoveAt(_undo.Count - 1);
        else
            _redo.Clear();
    }

    /// <summary>Runs one edit as a step of its own.</summary>
    public void Change(Action<CustomMarkingArt> edit)
    {
        Begin();
        edit(Art);
        End();
    }

    /// <summary>The column a column mirrors to. It may lie off the facing, where nothing is drawn.</summary>
    public int MirrorX(int x)
    {
        return MirrorAxis - x;
    }

    /// <summary>
    /// Draws a straight run of pixels on a frame, as a fast drag skips some between two mouse positions. Ends may
    /// lie outside the facing; only the part inside is drawn. While mirroring, the run is drawn on the other half
    /// as well.
    /// </summary>
    public void Line(int frame, int facing, Vector2i from, Vector2i to, Rgba32 ink)
    {
        Mirrored(facing, from, to, (at, x, y) =>
        {
            if (ink.A == 0 || Allowed == null || Allowed(at, x, y))
                Art.SetPixel(frame, at, x, y, ink);
        });
    }

    /// <summary>
    /// Erases the body along a straight run of pixels, or brings it back, mirrored like <see cref="Line"/>. The
    /// body can only be erased where drawing is allowed; it can be brought back anywhere.
    /// </summary>
    public void EraseLine(int facing, Vector2i from, Vector2i to, bool erased)
    {
        Mirrored(facing, from, to, (at, x, y) =>
        {
            if (!erased || Allowed == null || Allowed(at, x, y))
                Art.SetErased(at, x, y, erased);
        });
    }

    /// <summary>
    /// Makes the drawn pixels along a straight run of a frame glow, or stop glowing, mirrored like <see cref="Line"/>.
    /// Undrawn pixels are passed over.
    /// </summary>
    public void GlowLine(int frame, int facing, Vector2i from, Vector2i to, bool glowing)
    {
        Mirrored(facing, from, to, (at, x, y) => Art.SetGlow(frame, at, x, y, glowing));
    }

    /// <summary>
    /// Fills from a pixel of a frame, while mirroring from the pixel across the middle too, and while side mirroring
    /// from the same pixels on the other side view.
    /// </summary>
    public void Fill(int frame, int facing, int x, int y, Rgba32 ink)
    {
        MirroredAt(facing, x, y, (at, atX, atY) =>
        {
            Func<int, int, bool>? reach = null;
            if (Allowed is { } allowed && ink.A != 0)
                reach = (reachX, reachY) => allowed(at, reachX, reachY);

            Art.Fill(frame, at, atX, atY, ink, reach);
        });
    }

    /// <summary>Makes a same-coloured patch of a frame glow or stop glowing, mirrored like <see cref="Fill"/>.</summary>
    public void GlowFill(int frame, int facing, int x, int y, bool glowing)
    {
        MirroredAt(facing, x, y, (at, atX, atY) => Art.FillGlow(frame, at, atX, atY, glowing));
    }

    /// <summary>The other side view of a side view, or null for the front and back.</summary>
    public static int? OtherSide(int facing)
    {
        return facing switch
        {
            CustomMarkingArt.East => CustomMarkingArt.West,
            CustomMarkingArt.West => CustomMarkingArt.East,
            _ => null,
        };
    }

    /// <summary>The column a column of a side view shows up in on the other side view.</summary>
    private int SideX(int x)
    {
        return SideAxis - x;
    }

    /// <summary>The side view a stroke on a facing is copied to, or null when side mirroring doesn't reach it.</summary>
    private int? SideOf(int facing)
    {
        return SideMirror ? OtherSide(facing) : null;
    }

    /// <summary>Runs a line through <paramref name="plot"/>, with the facing, for every copy the mirrors make of it.</summary>
    private void Mirrored(int facing, Vector2i from, Vector2i to, Action<int, int, int> plot)
    {
        var side = SideOf(facing);
        Action<int, int> both = (x, y) =>
        {
            plot(facing, x, y);
            if (side is { } other)
                plot(other, SideX(x), y);
        };

        var tip = Tip(Brush);
        Run(from, to, (x, y) => Stamp(tip, x, y, false, both));
        if (Mirror)
            Run(new Vector2i(MirrorX(from.X), from.Y), new Vector2i(MirrorX(to.X), to.Y), (x, y) => Stamp(tip, x, y, true, both));
    }

    /// <summary>The pixels each brush covers, by size from 1.</summary>
    private static readonly Vector2i[][] Tips = Enumerable.Range(1, MaxBrush).Select(MakeTip).ToArray();

    /// <summary>
    /// The pixels a brush covers around the one under the cursor, which is the middle one or, for an even size, the
    /// top left of the middle four.
    /// </summary>
    public static IReadOnlyList<Vector2i> Tip(int size)
    {
        return Tips[Math.Clamp(size, 1, MaxBrush) - 1];
    }

    /// <summary>Whether a brush covers the pixel at an offset from the one under the cursor.</summary>
    public static bool InTip(int size, int x, int y)
    {
        size = Math.Clamp(size, 1, MaxBrush);
        var low = -(size - 1) / 2;
        var centre = low + (size - 1) / 2f;
        var radius = size / 2f;
        return x >= low && x < low + size && y >= low && y < low + size
               && (x - centre) * (x - centre) + (y - centre) * (y - centre) <= radius * radius;
    }

    private static Vector2i[] MakeTip(int size)
    {
        var low = -(size - 1) / 2;
        var tip = new List<Vector2i>();
        for (var y = low; y < low + size; y++)
        {
            for (var x = low; x < low + size; x++)
            {
                if (InTip(size, x, y))
                    tip.Add(new Vector2i(x, y));
            }
        }

        return tip.ToArray();
    }

    /// <summary>Plots a brush's pixels about a point of the facing, turned left for right on the mirrored half.</summary>
    private void Stamp(IReadOnlyList<Vector2i> tip, int x, int y, bool mirrored, Action<int, int> plot)
    {
        foreach (var offset in tip)
        {
            var (atX, atY) = (x + (mirrored ? -offset.X : offset.X), y + offset.Y);
            if (Art.OnCanvas(atX, atY))
                plot(atX, atY);
        }
    }

    /// <summary>Calls <paramref name="act"/> with the facing for a pixel and every copy the mirrors make of it.</summary>
    private void MirroredAt(int facing, int x, int y, Action<int, int, int> act)
    {
        var side = SideOf(facing);
        act(facing, x, y);
        if (side is { } other)
            act(other, SideX(x), y);

        if (!Mirror)
            return;

        act(facing, MirrorX(x), y);
        if (side is { } across)
            act(across, SideX(MirrorX(x)), y);
    }

    /// <summary>Calls <paramref name="plot"/> for each point on the straight run between two points, on the facing or off it.</summary>
    private void Run(Vector2i from, Vector2i to, Action<int, int> plot)
    {
        from = Bound(from);
        to = Bound(to);
        var steps = Math.Max(1, Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y)));
        for (var i = 0; i <= steps; i++)
        {
            var x = (int) MathF.Round(from.X + (to.X - from.X) * (i / (float) steps));
            var y = (int) MathF.Round(from.Y + (to.Y - from.Y) * (i / (float) steps));
            plot(x, y);
        }
    }

    /// <summary>Keeps a point within reach, so a line to it is a bounded amount of work.</summary>
    private static Vector2i Bound(Vector2i point)
    {
        return new Vector2i(Math.Clamp(point.X, -MaxReach, MaxReach), Math.Clamp(point.Y, -MaxReach, MaxReach));
    }

    public void Undo()
    {
        Step(_undo, _redo);
    }

    public void Redo()
    {
        Step(_redo, _undo);
    }

    private void Step(List<CustomMarkingArt> from, List<CustomMarkingArt> to)
    {
        End();
        if (from.Count == 0)
            return;

        to.Add(Art.Clone());
        Art.Restore(from[^1]);
        from.RemoveAt(from.Count - 1);
    }
}
