using System.Linq;
using System.Numerics;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// Cloaks on bodies with a tail: laid over the back, split where the tail comes out, with the hem running up along both
/// edges of the slit and over the tail's root. It says which pixel of the cloak's art each pixel of the canvas shows.
/// </summary>
public static class BodyRigDrape
{
    /// <summary>The shares of a human's back and legs, as they show from behind, that a garment covers to hang down the back.</summary>
    public const float BackCover = 0.7f;

    public const float LegCover = 0.12f;

    /// <summary>The alpha over which a pixel of a garment counts as cloth.</summary>
    public const byte Cloth = 64;

    /// <summary>A tail that comes out this near the middle of the body comes out of the middle.</summary>
    private const double Snap = 2;

    /// <summary>The share of its smaller side to its larger that makes a tail one that is alike on both sides, such as a fan.</summary>
    private const double Even = 0.75;

    /// <summary>How thick a tail is taken for whose place was given and that is nowhere on the body.</summary>
    private const double GivenThickness = 3;

    /// <summary>The slit is half as wide as the tail's root, within these, and opens by so much for each row down.</summary>
    private const double MinHalf = 1;

    private const double MaxHalf = 1.5;

    private const double Opens = 0.25;

    /// <summary>How far the hem rises beside the slit, and how many columns away it starts to.</summary>
    private const double Lift = 2;

    private const double LiftReach = 5;

    /// <summary>The rows of cloth there should be under a tail's root for a slit, and how much longer a cloak is made for that.</summary>
    private const double Under = 7;

    private const double Longer = 1.25;

    /// <summary>The hem along the slit is taken from so many columns of it over and over.</summary>
    private const int HemRun = 4;

    /// <summary>Whether a garment hangs down a human's back, as cloaks do and scarves and mantles don't.</summary>
    /// <param name="shows">Whether it covers a pixel of the 32x32 frame, seen from behind.</param>
    public static bool Hangs(BodyRigHuman human, Func<int, bool> shows)
    {
        const int behind = 1;
        int back = 0, legs = 0, onBack = 0, onLegs = 0;
        for (var i = 0; i < human.Shown[behind].Length; i++)
        {
            var part = human.Shown[behind][i];
            if (part == (int) BodyRigWear.Torso - 1)
            {
                back++;
                onBack += shows(i) ? 1 : 0;
            }
            else if (BodyRigFabric.IsLeg(human, behind, i))
            {
                legs++;
                onLegs += shows(i) ? 1 : 0;
            }
        }

        return onBack >= back * BackCover && onLegs >= legs * LegCover;
    }

    /// <summary>
    /// Where a body's tail comes out of it in a facing, in pixels of the canvas, and how thick it is there: the end of the
    /// tail that lies on the body, farthest along it from its tip. Null without a tail there.
    /// </summary>
    public static (double X, double Y, double Thick)? Root(BodyRigData rig, bool[] showing, int facing)
    {
        var size = rig.Canvas;
        var tail = Mask(rig, facing, size, 1, i => showing[i] && rig.Parts[i].Kind == BodyRigKind.Tail);
        var body = Body(rig, showing, facing);
        var all = Enumerable.Range(0, tail.Length).Where(i => tail[i]).ToList();
        var on = all.FindAll(i => body[i]);
        if (on.Count == 0)
            return null;

        var off = all.FindAll(i => !body[i]);
        if (off.Count == 0)
            off = all;

        var middle = (X: on.Average(i => i % size), Y: on.Average(i => i / size));
        var from = on.MinBy(i => Math.Pow(i % size - middle.X, 2) + Math.Pow(i / size - middle.Y, 2));
        var away = Walk(tail, size, from);
        var along = Walk(tail, size, off.MaxBy(i => away[i]));
        var far = on.Max(i => along[i]);
        var end = on.FindAll(i => along[i] >= far - 1);
        var (x, y) = (end.Average(i => i % size), end.Average(i => i / size));
        var thick = all.Count(i => along[i] >= far - 5 && along[i] <= far - 1) / 5.0;

        var row = Math.Clamp((int) Math.Round(y), 0, size - 1);
        var spans = BodyRigBaker.Rows(body, size)!.Value;
        row = Math.Clamp(row, spans.Top, spans.Bottom);
        var centre = (spans.First[row] + spans.Last[row]) / 2.0;
        if (Math.Abs(centre - x) <= Snap)
            return (centre, y, thick);

        // A fan of tails has no one end: its root is in the middle, where it is on the body.
        var left = all.Count(i => i % size < centre);
        var right = all.Count(i => i % size > centre);
        var near = on.FindAll(i => Math.Abs(i % size - centre) <= 1);
        if (near.Count > 0 && Math.Min(left, right) >= Even * Math.Max(left, right))
            return (centre, near.Average(i => i / size), thick);

        return (x, y, thick);
    }

    /// <summary>For each pixel of the canvas, the pixel of a cloak's art it shows, or -1.</summary>
    /// <param name="rig">The body as it is in the frame shown.</param>
    /// <param name="box">The box the cloak is draped in, or that says that it is split where it is placed.</param>
    /// <param name="place">Where it is placed. It isn't turned.</param>
    /// <param name="cloth">Which pixels of the art are cloth, row by row.</param>
    /// <param name="size">How wide and high the art is.</param>
    public static int[] Lay(BodyRigData rig, bool[] showing, int facing, BodyRigBox box, BodyRigPlace place, bool[] cloth, int size)
    {
        var bare = new int[rig.Canvas * rig.Canvas];
        Array.Fill(bare, -1);
        if (BodyRigBaker.Rows(cloth, size) is not { } art)
            return bare;

        var root = Root(rig, showing, facing);
        if (box.HasRoot)
            root = (box.RootX, box.RootY, root?.Thick ?? GivenThickness);

        var laid = box.Stretch == BodyRigStretch.Drape ? Over(rig, showing, facing, box, place.Flip, art, size, bare) : Where(rig, place, size, bare);
        for (var i = 0; i < laid.Length; i++)
        {
            if (laid[i] >= 0 && !cloth[laid[i]])
                laid[i] = -1;
        }

        if (root is not { } at || Lengthen(laid, rig.Canvas, at.Y) is not { } hung)
            return laid;

        return Split(hung, rig.Canvas, at, cloth, size);
    }

    /// <summary>The cloak in its box, no wider than the body and hanging straight down from where that is widest.</summary>
    private static int[] Over(BodyRigData rig, bool[] showing, int facing, BodyRigBox box, bool flip, BodyRigBaker.RowSpans art, int size, int[] bare)
    {
        var canvas = rig.Canvas;
        var laid = (int[]) bare.Clone();
        var body = BodyRigBaker.Rows(Body(rig, showing, facing), canvas);
        int first = size, last = -1, widest = 1;
        for (var y = art.Top; y <= art.Bottom; y++)
        {
            (first, last) = (Math.Min(first, art.First[y]), Math.Max(last, art.Last[y]));
            widest = Math.Max(widest, art.Last[y] - art.First[y] + 1);
        }

        // No larger than any other item in a box may be.
        const int most = BodyRigRules.MaxScale / BodyRigRules.FullScale;
        var width = Math.Min(box.Width, widest * most);
        var height = Math.Min(box.Height, (art.Bottom - art.Top + 1) * most);
        var middle = box.Left + (box.Width - 1) / 2.0;
        var from = (first + last) / 2.0;
        int low = canvas, high = -1;
        for (var y = Math.Max(box.Top, 0); y < box.Top + height && y < canvas; y++)
        {
            var row = BodyRigBaker.Spread(y, box.Top, box.Top + height - 1, art.Top, art.Bottom);
            var a = middle + (art.First[row] - from) * width / widest;
            var b = middle + (art.Last[row] - from) * width / widest;
            if (body is { } spans && y >= spans.Top && y <= spans.Bottom)
            {
                (low, high) = (Math.Min(low, spans.First[y]), Math.Max(high, spans.Last[y]));
                (a, b) = (Math.Max(a, low), Math.Min(b, high));
            }

            var (start, end) = ((int) Math.Floor(a + 0.5), (int) Math.Floor(b + 0.5));
            for (var x = Math.Max(start, 0); x <= end && x < canvas; x++)
            {
                var column = BodyRigBaker.Spread(flip ? start + end - x : x, start, end, art.First[row], art.Last[row]);
                laid[y * canvas + x] = row * size + column;
            }
        }

        return laid;
    }

    /// <summary>The cloak where its anchor places it.</summary>
    private static int[] Where(BodyRigData rig, BodyRigPlace place, int size, int[] bare)
    {
        var laid = (int[]) bare.Clone();
        var middle = BodyRigFit.Middle(rig) + (Vector2) place.Move;
        var half = new Vector2(size, size) / 2;
        for (var i = 0; i < laid.Length; i++)
        {
            var at = (place.Find(new Vector2(i % rig.Canvas + 0.5f, i / rig.Canvas + 0.5f) - middle) + half).Floored();
            if (at.X >= 0 && at.Y >= 0 && at.X < size && at.Y < size)
                laid[i] = at.Y * size + at.X;
        }

        return laid;
    }

    /// <summary>The cloak long enough to be split under a row; null when that isn't on it.</summary>
    private static int[]? Lengthen(int[] laid, int canvas, double root)
    {
        int top = canvas, bottom = -1;
        for (var i = 0; i < laid.Length; i++)
        {
            if (laid[i] >= 0)
                (top, bottom) = (Math.Min(top, i / canvas), Math.Max(bottom, i / canvas));
        }

        if (root <= top || root >= bottom)
            return null;

        if (bottom >= root + Under)
            return laid;

        var to = Math.Min((int) Math.Round(root + Under), top + (int) Math.Round((bottom - top) * Longer));
        var longer = new int[laid.Length];
        Array.Fill(longer, -1);
        for (var y = top; y <= to && y < canvas; y++)
        {
            Array.Copy(laid, BodyRigBaker.Spread(y, top, to, top, bottom) * canvas, longer, y * canvas, canvas);
        }

        return longer;
    }

    private static int[] Split(int[] laid, int canvas, (double X, double Y, double Thick) root, bool[] cloth, int size)
    {
        var tops = new int[canvas];
        var bottoms = new int[canvas];
        Array.Fill(tops, canvas);
        Array.Fill(bottoms, -1);
        for (var i = 0; i < laid.Length; i++)
        {
            if (laid[i] >= 0)
                (tops[i % canvas], bottoms[i % canvas]) = (Math.Min(tops[i % canvas], i / canvas), Math.Max(bottoms[i % canvas], i / canvas));
        }

        var low = bottoms.Max();
        var column = (int) Math.Round(root.X);
        if (column < 0 || column >= canvas || tops[column] >= root.Y || root.Y >= low - 1)
            return laid;

        var half = Math.Min(MaxHalf, Math.Max(MinHalf, root.Thick / 2));
        bool Open(int x, int y) => y >= root.Y && Math.Abs(x - root.X) <= half - 0.5 + (y - root.Y) * Opens
                                   || Math.Pow(x - root.X, 2) + Math.Pow(y - root.Y, 2) < half * half;

        var split = new int[laid.Length];
        Array.Fill(split, -1);
        for (var x = 0; x < canvas; x++)
        {
            if (bottoms[x] < 0)
                continue;

            // The hem rises towards the slit: all of a column's cloth is laid over what is left of its height.
            var strip = new List<int>();
            for (var y = tops[x]; y <= bottoms[x]; y++)
            {
                if (laid[y * canvas + x] >= 0)
                    strip.Add(laid[y * canvas + x]);
            }

            var end = bottoms[x] - (int) Math.Round(Lift * Math.Max(0, 1 - Math.Abs(x - root.X) / LiftReach));
            for (var y = tops[x]; y <= end; y++)
            {
                if (!Open(x, y))
                    split[y * canvas + x] = strip[end > tops[x] ? BodyRigBaker.Spread(y, tops[x], end, 0, strip.Count - 1) : 0];
            }
        }

        // The garment's own hem goes along the slit, one pixel after another from where the slit meets it.
        var hem = new Dictionary<int, int>();
        for (var i = 0; i < cloth.Length; i++)
        {
            if (cloth[i])
                hem[i % size] = Math.Max(hem.GetValueOrDefault(i % size, -1), i / size);
        }

        var columns = hem.Keys.Order().ToList();
        var edged = (int[]) split.Clone();
        for (var i = 0; i < split.Length; i++)
        {
            var (x, y) = (i % canvas, i / canvas);
            if (split[i] < 0 || !Open(x - 1, y) && !Open(x + 1, y) && !Open(x, y - 1) && !Open(x, y + 1))
                continue;

            var to = split[i] % size + (x < root.X ? -1 : 1) * (Math.Max(0, low - y) % HemRun);
            var nearest = columns.MinBy(known => Math.Abs(known - to));
            edged[i] = hem[nearest] * size + nearest;
        }

        return edged;
    }

    /// <summary>What a cloak lies on: all that shows but the head and the tail.</summary>
    private static bool[] Body(BodyRigData rig, bool[] showing, int facing)
    {
        return Mask(rig, facing, rig.Canvas, BodyRigRules.SolidAlpha,
            i => showing[i] && rig.Parts[i].Kind is not (BodyRigKind.Tail or BodyRigKind.Head));
    }

    private static bool[] Mask(BodyRigData rig, int facing, int size, byte alpha, Func<int, bool> takes)
    {
        var mask = new bool[size * size];
        for (var p = 0; p < rig.Parts.Count; p++)
        {
            if (!takes(p))
                continue;

            for (var i = 0; i < mask.Length; i++)
            {
                mask[i] |= rig.Parts[p].Pixels[BodyRigRules.PixelIndex(size, facing, i % size, i / size) + 3] >= alpha;
            }
        }

        return mask;
    }

    /// <summary>How many steps each pixel of a mask is from one of them, going over the mask; -1 for those out of reach.</summary>
    private static int[] Walk(bool[] mask, int size, int from)
    {
        var steps = new int[mask.Length];
        Array.Fill(steps, -1);
        steps[from] = 0;
        var next = new Queue<int>();
        next.Enqueue(from);
        while (next.TryDequeue(out var at))
        {
            for (var y = Math.Max(0, at / size - 1); y <= Math.Min(size - 1, at / size + 1); y++)
            {
                for (var x = Math.Max(0, at % size - 1); x <= Math.Min(size - 1, at % size + 1); x++)
                {
                    var to = y * size + x;
                    if (!mask[to] || steps[to] >= 0)
                        continue;

                    steps[to] = steps[at] + 1;
                    next.Enqueue(to);
                }
            }
        }

        return steps;
    }
}
