using System.Globalization;
using System.Numerics;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;

namespace Content.Client._WG.RaceProtogen;

/// <summary>
/// A pixel of a visor's screen. X and Y are where it goes on the sprite. Across and Down are where it is on the face, in
/// half pixels of the body from the middle. Out and Row say how far it is to the edge of the outline, 1 or -1 being on it.
/// </summary>
public readonly record struct WGVisorPoint(int X, int Y, float Across, float Down, float Out, float Row);

/// <summary>The screen in one facing.</summary>
public sealed class WGVisorSide(int facing, int size)
{
    /// <summary>South, north, east or west, as a sheet has them.</summary>
    public readonly int Facing = facing;

    /// <summary>The whole outline, row by row, also where something lies over it.</summary>
    public readonly bool[] Inside = new bool[size * size];

    /// <summary>The pixels that show.</summary>
    public readonly List<WGVisorPoint> Points = new();

    /// <summary>How much longer the face is along the head than across the front of it.</summary>
    public float Stretch = 1f;

    /// <summary>Whether the face shows on it, and not only the screen.</summary>
    public bool HasFace = true;

    /// <summary>Whether only its edge is seen, which a rim on both ends would fill.</summary>
    public bool IsThin;
}

/// <summary>
/// The outline a visor is drawn in, from every side: the one its design makes on the head of a species, or the one a player drew
/// as part of a custom body.
/// </summary>
public sealed class WGVisorScreen
{
    public const int South = 0, North = 1, East = 2, West = 3;

    /// <summary>The width and height of a facing of an own head's: 16 pixels of the body, from 8 left of its edge and its top.</summary>
    public const int HeadSize = 32;

    /// <summary>Pixels of the sprite for one of the body there.</summary>
    public const int HeadDetail = 2;

    /// <summary>The front of a visor as large as the faces are drawn for, in half pixels from the middle.</summary>
    private const float HalfWidth = 7, HalfHeight = 6;

    /// <summary>The longest side on which only the edge of a screen is seen.</summary>
    private const float ThinSide = 4;

    /// <summary>Tells outlines apart: equal ones have the same.</summary>
    public readonly string Key;

    /// <summary>The width and height of a facing, in pixels of the sprite.</summary>
    public readonly int Size;

    public readonly List<WGVisorSide> Sides = new();

    /// <summary>How far apart the parts of a face are.</summary>
    public Vector2 Spread = Vector2.One;

    public WGVisorScreen(string key, int size)
    {
        Key = key;
        Size = size;
    }

    /// <summary>The screen of a design on the head of a species. It never leaves the head, and has nothing at the back.</summary>
    public static WGVisorScreen OnHead(WGVisorDesign design, WGVisorHeadPrototype head, WGVisorOutlinePrototype outline)
    {
        var screen = new WGVisorScreen(head.ID, HeadSize) { Spread = head.Spread };
        foreach (var facing in new[] { South, East, West })
        {
            var side = new WGVisorSide(facing, HeadSize);
            if (facing != South)
            {
                side.Stretch = head.SideLength * design.Wrap / (head.Half.X * design.Width);
                side.IsThin = head.SideLength <= ThinSide;
            }

            for (var y = 0; y < HeadSize; y++)
            {
                for (var x = 0; x < HeadSize; x++)
                {
                    if (!IsOnHead(head, facing, x, y))
                        continue;

                    var point = Place(design, head, facing, x, y);
                    if (!InOutline(outline, point.Out, point.Row, design.Tilt))
                        continue;

                    side.Inside[y * HeadSize + x] = true;
                    side.Points.Add(point);
                }
            }

            screen.Sides.Add(side);
        }

        return screen;
    }

    private static WGVisorPoint Place(WGVisorDesign design, WGVisorHeadPrototype head, int facing, int x, int y)
    {
        var width = head.Half.X * design.Width / 100f;
        var scale = design.Height / 100f;
        float across, down, along, height;
        if (facing == South)
        {
            across = x + 0.5f - head.Center.X - design.Side;
            down = y + 0.5f - head.Center.Y - design.Drop;
            along = across / width;
            height = head.Half.Y * scale;
        }
        else
        {
            // From the side the face starts at the tip of the head and runs back along it. East shows the left half, and west
            // mirrors it.
            var fromLeft = facing == East ? x : HeadSize - 1 - x;
            var side = facing == East ? -1 : 1;
            var length = head.SideLength * design.Wrap / 100f;
            var fromEdge = HeadFront(head, y) - fromLeft - 0.5f;
            // Half as far as from the front, or it would leave this side of the head altogether.
            var aside = design.Side / 2f;
            across = side * (Tip(head) - fromLeft - 0.5f) * width / length - aside;
            along = side * fromEdge / length - aside / width;
            height = head.SideHalf * scale;
            down = y + 0.5f - head.SideMiddle - design.Drop - design.Tilt * (fromEdge / length - 0.5f);
        }

        down -= design.Curve * 0.35f * (along * along - 0.33f);
        return new WGVisorPoint(x, y, across, down, along, down / height);
    }

    /// <summary>Whether a point is within an outline. Both ways run from -1 to 1 over the whole of it.</summary>
    public static bool InOutline(WGVisorOutlinePrototype outline, float along, float row, int tilt)
    {
        if (MathF.Abs(row) > 1f)
            return false;

        var at = (row + 1f) / 2f;
        var width = Between(outline.Rows, at);
        if (width <= 0f)
            return false;

        // Leaning forward makes the top narrower, leaning back the bottom.
        width *= 1f + tilt * 0.03f * row;
        var gap = outline.Gap.Count > 0 ? Between(outline.Gap, at) : 0f;
        return MathF.Abs(along) <= width && MathF.Abs(along) >= gap;
    }

    /// <summary>A value of a list at a point from 0 to 1. A 0 stays one all the way, so an outline ends without a spike.</summary>
    private static float Between(List<float> values, float at)
    {
        if (values.Count == 0)
            return 0f;

        var point = Math.Clamp(at * values.Count - 0.5f, 0f, values.Count - 1);
        var first = (int) point;
        var second = Math.Min(first + 1, values.Count - 1);
        var part = point - first;
        if (values[first] <= 0f || values[second] <= 0f)
            return part < 0.5f ? values[first] : values[second];

        return MathHelper.Lerp(values[first], values[second], part);
    }

    /// <summary>Whether a pixel is on the head, or right beside it on one that a visor stands out from.</summary>
    private static bool IsOnHead(WGVisorHeadPrototype head, int facing, int x, int y)
    {
        var rows = facing == South ? head.Front : head.Side;
        if (facing == West)
            x = HeadSize - 1 - x;

        return IsHead(rows, x, y) || head.Margin > 0
            && (IsHead(rows, x - 1, y) || IsHead(rows, x + 1, y) || IsHead(rows, x, y - 1) || IsHead(rows, x, y + 1));
    }

    private static bool IsHead(List<string> rows, int x, int y)
    {
        return x >= 0 && y >= 0 && y / 2 < rows.Count && x / 2 < rows[y / 2].Length && rows[y / 2][x / 2] == '#';
    }

    /// <summary>Where the head ends in front, seen from the side, without the steps of its pixels.</summary>
    private static float HeadFront(WGVisorHeadPrototype head, int y)
    {
        var point = (y + 0.5f) / 2f - 0.5f;
        var first = (int) MathF.Floor(point);
        var one = End(head, first);
        var two = End(head, first + 1);
        if (one <= 0 && two <= 0)
            return Tip(head);
        if (one <= 0 || two <= 0)
            return Math.Max(one, two);

        return MathHelper.Lerp(one, two, point - first);
    }

    /// <summary>Where the head reaches farthest in front, seen from the side.</summary>
    private static float Tip(WGVisorHeadPrototype head)
    {
        var tip = 0;
        for (var row = 0; row < head.Side.Count; row++)
        {
            tip = Math.Max(tip, End(head, row));
        }

        return tip;
    }

    private static int End(WGVisorHeadPrototype head, int row)
    {
        return row >= 0 && row < head.Side.Count ? (head.Side[row].LastIndexOf('#') + 1) * 2 : 0;
    }

    /// <summary>
    /// The screen in an outline a player drew. The face is as large as it was made for, or a whole number of times that on a
    /// larger screen. From the side it starts at the front edge and runs back over all of the outline, and a screen at the
    /// back shows none.
    /// </summary>
    /// <param name="detail">Pixels of the sprite for one of the body, 1 or 2.</param>
    /// <param name="inside">Per facing, row by row, the outline in pixels of the body on a square of this size.</param>
    /// <param name="shown">Per facing, those of them that nothing lies over.</param>
    public static WGVisorScreen Drawn(string key, int span, int detail, bool[][] inside, bool[][] shown)
    {
        var screen = new WGVisorScreen(key, span * detail);
        var boxes = new UIBox2i?[BodyRigRules.Facings];
        for (var f = 0; f < boxes.Length; f++)
        {
            boxes[f] = Box(inside[f], span);
        }

        // How large the face is goes by the front, and without one by a side.
        if ((boxes[South] ?? boxes[East] ?? boxes[West] ?? boxes[North]) is not { } front)
            return screen;

        var width = (float) front.Width;
        var times = MathF.Max(1f, MathF.Floor(MathF.Min(width / HalfWidth, front.Height / HalfHeight) + 0.25f));
        for (var f = 0; f < boxes.Length; f++)
        {
            if (boxes[f] is not { } box)
                continue;

            var profile = f is East or West;
            var side = new WGVisorSide(f, screen.Size) { HasFace = f != North };
            // In half pixels of the body, as the faces are.
            var length = box.Width * 2f;
            if (profile)
                side.Stretch = length / width;

            for (var y = 0; y < screen.Size; y++)
            {
                for (var x = 0; x < screen.Size; x++)
                {
                    var from = y / detail * span + x / detail;
                    if (!inside[f][from])
                        continue;

                    side.Inside[y * screen.Size + x] = true;
                    if (!shown[f][from])
                        continue;

                    var atX = (x + 0.5f) * 2 / detail;
                    var down = (y + 0.5f) * 2 / detail - (box.Top + box.Bottom);
                    float across, along;
                    if (profile)
                    {
                        var back = f == East ? box.Right * 2 - atX : atX - box.Left * 2;
                        along = (f == East ? -1 : 1) * back / length;
                        across = along * width;
                    }
                    else
                    {
                        across = atX - (box.Left + box.Right);
                        along = across / box.Width;
                    }

                    side.Points.Add(new WGVisorPoint(x, y, across / times, down / times, along, down / box.Height));
                }
            }

            screen.Sides.Add(side);
        }

        return screen;
    }

    /// <summary>The box around what is set, or null for nothing.</summary>
    private static UIBox2i? Box(bool[] inside, int span)
    {
        int left = span, top = span, right = 0, bottom = 0;
        for (var i = 0; i < inside.Length; i++)
        {
            if (!inside[i])
                continue;

            left = Math.Min(left, i % span);
            right = Math.Max(right, i % span + 1);
            top = Math.Min(top, i / span);
            bottom = Math.Max(bottom, i / span + 1);
        }

        return right == 0 ? null : new UIBox2i(left, top, right, bottom);
    }
}

/// <summary>
/// The visor of a custom body in one frame of it: the outline its player drew, on the smallest square that holds it from
/// every side, and where on the body that is.
/// </summary>
public sealed class WGVisorCut
{
    /// <summary>The largest outline drawn in half pixels, in pixels of the body. A larger one is drawn in whole ones.</summary>
    private const int MaxFine = 32;

    public readonly WGVisorScreen Screen;

    /// <summary>The corner of the square on the canvas while the part is where it rests.</summary>
    public readonly Vector2i Corner;

    /// <summary>The width and height of the square, in pixels of the body.</summary>
    public readonly int Span;

    /// <summary>Pixels of the sprite for one of the body.</summary>
    public int Detail => Screen.Size / Span;

    /// <summary>About how much memory it takes.</summary>
    public long Bytes
    {
        get
        {
            long bytes = Art.Length;
            foreach (var side in Screen.Sides)
            {
                bytes += side.Inside.Length + side.Points.Count * PointBytes;
            }

            return bytes;
        }
    }

    private const int PointBytes = 24;

    /// <summary>How far the frame moves the part, per facing.</summary>
    public readonly Vector2i[] Moves;

    /// <summary>The art of the part as sheets of the square, for a visor that has no face of its own.</summary>
    public readonly byte[] Art;

    /// <summary>Tells the art apart, as <see cref="WGVisorScreen.Key"/> does the outline.</summary>
    public readonly string ArtKey;

    private WGVisorCut(WGVisorScreen screen, Vector2i corner, int span, Vector2i[] moves, byte[] art, string artKey)
    {
        Screen = screen;
        Corner = corner;
        Span = span;
        Moves = moves;
        Art = art;
        ArtKey = artKey;
    }

    /// <summary>Cuts the visor out of a body. Null for one without a visor, or when nothing of it shows.</summary>
    /// <param name="showing">Which parts of the body show.</param>
    /// <param name="frame">The frame of an animation it is in, or null while it stands.</param>
    /// <param name="overEyes">Whether it lies over parts in the color of the eyes, as a face takes the place of those.</param>
    public static WGVisorCut? Of(BodyRigData rig, bool[] showing, BodyRigFrame? frame, bool overEyes)
    {
        var part = WGVisorParts.Find(rig);
        if (part < 0 || !showing[part])
            return null;

        var posed = frame == null ? rig : BodyRigPose.Apply(rig, frame);
        // Art drawn for the frame is where it is drawn.
        var moves = frame == null || frame.Get(part)?.Pixels != null
            ? new Vector2i[BodyRigRules.Facings]
            : BodyRigPose.Moves(rig, frame)[part];

        var canvas = rig.Canvas;
        var pixels = posed.Parts[part].Pixels;
        if (pixels.Length != BodyRigRules.SheetBytes(canvas))
            return null;

        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = 0; y < canvas; y++)
            {
                for (var x = 0; x < canvas; x++)
                {
                    if (!IsSolid(pixels, canvas, f, x, y))
                        continue;

                    left = Math.Min(left, x - moves[f].X);
                    right = Math.Max(right, x - moves[f].X + 1);
                    top = Math.Min(top, y - moves[f].Y);
                    bottom = Math.Max(bottom, y - moves[f].Y + 1);
                }
            }
        }

        if (left > right)
            return null;

        var span = Math.Max(right - left, bottom - top);
        var inside = new bool[BodyRigRules.Facings][];
        var shown = new bool[BodyRigRules.Facings][];
        var art = new byte[BodyRigRules.SheetBytes(span)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            inside[f] = new bool[span * span];
            shown[f] = new bool[span * span];
            var over = Over(posed, showing, part, f, overEyes);
            for (var y = 0; y < span; y++)
            {
                for (var x = 0; x < span; x++)
                {
                    var atX = x + left + moves[f].X;
                    var atY = y + top + moves[f].Y;
                    if (atX < 0 || atY < 0 || atX >= canvas || atY >= canvas || !IsSolid(pixels, canvas, f, atX, atY))
                        continue;

                    inside[f][y * span + x] = true;
                    shown[f][y * span + x] = !over.Exists(other => IsSolid(posed.Parts[other].Pixels, canvas, f, atX, atY));
                    Array.Copy(pixels, BodyRigRules.PixelIndex(canvas, f, atX, atY), art, BodyRigRules.PixelIndex(span, f, x, y), 4);
                }
            }
        }

        var detail = span <= MaxFine ? 2 : 1;
        var key = KeyOf(span, inside, shown);
        return new WGVisorCut(WGVisorScreen.Drawn(key, span, detail, inside, shown), new Vector2i(left, top), span, moves, art, KeyOf(key, art));
    }

    /// <summary>The parts drawn over one at its depth. What is at another depth is on layers of its own.</summary>
    private static List<int> Over(BodyRigData rig, bool[] showing, int part, int facing, bool overEyes)
    {
        var order = BodyRigBaker.Ordered(rig, showing, facing, rig.Parts[part].Depth[facing]);
        order.RemoveRange(0, order.IndexOf(part) + 1);
        if (overEyes)
            order.RemoveAll(other => rig.Parts[other].Tint == BodyRigTint.Eyes);

        return order;
    }

    private static bool IsSolid(byte[] pixels, int canvas, int facing, int x, int y)
    {
        return pixels[BodyRigRules.PixelIndex(canvas, facing, x, y) + 3] >= BodyRigRules.SolidAlpha;
    }

    private static string KeyOf(int span, bool[][] inside, bool[][] shown)
    {
        var hash = 14695981039346656037UL;
        for (var f = 0; f < inside.Length; f++)
        {
            for (var i = 0; i < inside[f].Length; i++)
            {
                hash = Mix(hash, (byte) ((inside[f][i] ? 1 : 0) + (shown[f][i] ? 2 : 0)));
            }
        }

        return $"cut-{span.ToString(CultureInfo.InvariantCulture)}-{hash.ToString("x16", CultureInfo.InvariantCulture)}";
    }

    private static string KeyOf(string outline, byte[] art)
    {
        var hash = 14695981039346656037UL;
        foreach (var value in art)
        {
            hash = Mix(hash, value);
        }

        return $"{outline}-{hash.ToString("x16", CultureInfo.InvariantCulture)}";
    }

    private static ulong Mix(ulong hash, byte value)
    {
        return unchecked((hash ^ value) * 1099511628211UL);
    }
}
