using System.Linq;
using System.Numerics;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// What a human's hands leave in the art of weapons held in them. That art is drawn around the hands, which hide the
/// handle: on a body that holds things elsewhere the weapon falls apart. The gaps are closed from the pixels on both sides
/// of each; no pixel of the weapon is changed, and what is too faint to be one of its is part of the gap. Where the hands are is
/// also where an item is gripped.
/// </summary>
public static class BodyRigGrip
{
    /// <summary>The longest gap that is closed, and the most pixels it is closed with across.</summary>
    private const int MaxGap = 6;

    private const int MaxThick = 4;

    /// <summary>The share of a gap that has to lie on a hand.</summary>
    private const double OnHand = 0.5;

    /// <summary>The alpha over which a pixel is the weapon's.</summary>
    private const byte Solid = 64;

    /// <summary>How far off level or upright a weapon still counts as that, in degrees.</summary>
    private const double Slant = 22.5;

    /// <summary>How many times as far an item has to spread along its axis as across it to be long.</summary>
    private const double LeastLong = 1.5;

    /// <summary>From how steep an angle an item is only taken for upright, not for a diagonal.</summary>
    private const double Upright = 75;

    /// <summary>How far from the angle its pixels spread along an item can lie on a diagonal, or level or upright.</summary>
    private const double DiagonalReach = 58;

    private const double SquareReach = 36;

    /// <summary>How many times as large the box counts at an angle at which such items aren't drawn.</summary>
    private const double Doubt = 1.1;

    /// <summary>The human parts that are hands, left and right.</summary>
    private static readonly int[] Hands = { (int) BodyRigWear.LHand - 1, (int) BodyRigWear.RHand - 1 };

    /// <summary>Those that cover what is held.</summary>
    private static readonly int[] Arms = { (int) BodyRigWear.LArm - 1, (int) BodyRigWear.RArm - 1, Hands[0], Hands[1] };

    /// <summary>The least pixels of a piece that isn't a speck, and of one that is half a weapon.</summary>
    private const int LeastPiece = 3;

    private const int LeastHalf = 10;

    /// <summary>How long the gap between two halves can be.</summary>
    private const int LeastGap = 2;

    private const int MaxHalfGap = 8;

    /// <summary>How far the art of the side opposite is moved to lie where the side's own does.</summary>
    private const int MirrorAcross = 10;

    private const int MirrorDown = 4;

    /// <summary>
    /// The art of a weapon in one facing with the gaps under a human's hands closed, and which pixels were added; null when
    /// there are none.
    /// </summary>
    /// <param name="art">Straight-alpha RGBA, row by row, with the human frame in its middle.</param>
    public static (byte[] Art, bool[] Added)? Close(BodyRigHuman human, int facing, byte[] art, int size)
    {
        var own = new int[size * size];
        var pieces = Pieces(art, size, own);
        if (pieces.Count < 2)
            return null;

        var hands = Hands.Select(hand => Around(human, facing, hand)).ToArray();
        var closed = (byte[]) art.Clone();
        var added = new bool[size * size];
        foreach (var (gap, from, to) in Links(pieces, size))
        {
            if (gap <= MaxGap && IsUnderHand(hands, from, to, size))
                Bridge(own, size, from, to, closed, added);
        }

        Fill(own, size, hands, closed, added);
        return added.Contains(true) ? (closed, added) : null;
    }

    /// <summary>
    /// Where an item is held in its art: the middle of what of it is under a human's hand, or halfway between the two for
    /// one held in both. In pixels from the middle of its sprite; null when no hand is on it.
    /// </summary>
    /// <param name="left">Whether the art is of the left hand.</param>
    /// <param name="points">The middles of the item's pixels, with those that close its gaps.</param>
    public static Vector2? Point(BodyRigHuman human, int facing, bool left, bool both, IReadOnlyCollection<Vector2> points)
    {
        Vector2? first = null, second = null;
        for (var h = 0; h < Hands.Length; h++)
        {
            if (!both && h != (left ? 0 : 1))
                continue;

            var hand = Around(human, facing, Hands[h], true);
            var held = points.Where(point => On(hand, (int) MathF.Floor(point.X) + BodyRigRules.FrameSize / 2, (int) MathF.Floor(point.Y) + BodyRigRules.FrameSize / 2, BodyRigRules.FrameSize)).ToList();
            if (held.Count == 0)
                continue;

            second = first;
            first = held.Aggregate(Vector2.Zero, (sum, point) => sum + point) / held.Count;
        }

        return second is { } other ? (first + other) / 2 : first;
    }

    /// <summary>
    /// The art of a weapon in one facing as it is without a human around it, and which pixels were added; null when it is
    /// that already. The gaps of its hands are closed first. If it still is in pieces from a side, as the far side of a
    /// rifle is, the near side is taken instead, mirrored. Then what an arm covered between two halves is closed. From
    /// behind it stays in the pieces that a body hides the middle of.
    /// </summary>
    /// <param name="other">The art in the facing opposite, for east and west.</param>
    public static (byte[] Art, bool[] Added)? Whole(BodyRigHuman human, int facing, byte[] art, byte[]? other, int size)
    {
        const int north = 1;
        var (whole, added) = Close(human, facing, art, size) ?? (art, new bool[size * size]);
        if (facing > north && other != null && IsApart(whole, size))
        {
            var (near, filled) = Close(human, BodyRigAnchor.OtherSide(facing + 1) - 1, other, size) ?? (other, new bool[size * size]);
            if (!IsApart(near, size) && Count(near) * 2 >= Count(whole))
                (whole, added) = Mirror(art, near, filled, size);
        }

        if (facing != north && Halves(human, facing, whole, size) is (var from, var to))
        {
            whole = (byte[]) whole.Clone();
            var own = new int[size * size];
            Pieces(whole, size, own);
            Bridge(own, size, from, to, whole, added);
        }

        return whole == art ? null : (whole, added);
    }

    private static int Count(byte[] art)
    {
        var count = 0;
        for (var i = 3; i < art.Length; i += 4)
        {
            count += art[i] > Solid ? 1 : 0;
        }

        return count;
    }

    /// <summary>Whether art is in several pieces, specks aside.</summary>
    private static bool IsApart(byte[] art, int size)
    {
        return Pieces(art, size, new int[size * size]).Count(piece => piece.Count >= LeastPiece) > 1;
    }

    /// <summary>The art of the side opposite, mirrored and moved to lie over as much of what the side shows itself as it can.</summary>
    private static (byte[] Art, bool[] Added) Mirror(byte[] own, byte[] other, bool[] filled, int size)
    {
        var shown = new List<Vector2i>();
        for (var i = 0; i < size * size; i++)
        {
            if (other[i * 4 + 3] > 0)
                shown.Add(new Vector2i(i % size, i / size));
        }

        bool Has(int x, int y) => x >= 0 && y >= 0 && x < size && y < size;
        var best = (Over: -1, Far: 0, X: 0, Y: 0);
        for (var down = -MirrorDown; down <= MirrorDown; down++)
        {
            for (var right = -MirrorAcross; right <= MirrorAcross; right++)
            {
                var over = 0;
                foreach (var at in shown)
                {
                    var (x, y) = (size - 1 - at.X + right, at.Y + down);
                    if (other[(at.Y * size + at.X) * 4 + 3] > Solid && Has(x, y) && own[(y * size + x) * 4 + 3] > Solid)
                        over++;
                }

                var far = Math.Abs(down) + Math.Abs(right);
                if (over > best.Over || over == best.Over && far < best.Far)
                    best = (over, far, right, down);
            }
        }

        var (art, added) = (new byte[own.Length], new bool[size * size]);
        foreach (var at in shown)
        {
            var (x, y) = (size - 1 - at.X + best.X, at.Y + best.Y);
            if (!Has(x, y))
                continue;

            Array.Copy(other, (at.Y * size + at.X) * 4, art, (y * size + x) * 4, 4);
            added[y * size + x] = filled[at.Y * size + at.X];
        }

        return (art, added);
    }

    /// <summary>
    /// Two thick halves of a weapon with a gap straight between them that an arm covered, however else they hang together,
    /// such as by a sling or a magazine: the pixels to join, or null.
    /// </summary>
    private static (int From, int To)? Halves(BodyRigHuman human, int facing, byte[] art, int size)
    {
        // What is at least two pixels thick both ways.
        var thick = new byte[art.Length];
        for (var i = 0; i < size * (size - 1); i++)
        {
            var block = new[] { i, i + 1, i + size, i + size + 1 };
            if (i % size == size - 1 || Array.Exists(block, at => art[at * 4 + 3] <= Solid))
                continue;

            foreach (var at in block)
            {
                thick[at * 4 + 3] = byte.MaxValue;
            }
        }

        var halves = Pieces(thick, size, new int[size * size]).Where(piece => piece.Count >= LeastHalf).OrderByDescending(piece => piece.Count).Take(2).ToList();
        if (halves.Count < 2)
            return null;

        halves.ForEach(half => half.Sort());
        int Apart(int a, int b) => Math.Max(Math.Abs(a / size - b / size), Math.Abs(a % size - b % size));
        var steps = halves[0].Min(from => halves[1].Min(to => Apart(from, to)));
        if (steps - 1 is < LeastGap or > MaxHalfGap)
            return null;

        var arms = Around(human, facing, Arms);
        ((int, int) Slant, int From, int To)? best = null;
        foreach (var from in halves[0])
        {
            foreach (var to in halves[1])
            {
                if (Apart(from, to) != steps)
                    continue;

                var (down, right) = (to / size - from / size, to % size - from % size);
                int open = 0, covered = 0;
                for (var i = 1; i < steps; i++)
                {
                    var (x, y) = ((int) Math.Round(from % size + right * i / (double) steps), (int) Math.Round(from / size + down * i / (double) steps));
                    if (art[(y * size + x) * 4 + 3] > Solid)
                        continue;

                    open++;
                    covered += On(arms, x, y, size) ? 1 : 0;
                }

                // As straight as can be, and as high up.
                var slant = (Math.Min(Math.Abs(down), Math.Abs(right)), from / size);
                if (open >= LeastGap && covered >= OnHand * open && (best == null || slant.CompareTo(best.Value.Slant) < 0))
                    best = (slant, from, to);
            }
        }

        return best is { } found ? (found.From, found.To) : null;
    }

    /// <summary>
    /// Where a case, a box or a bag is held: by the handle, which is at the top of it and the middle of its width. A human's
    /// hand is drawn over that, and what of the art is under the hand is the box.
    /// </summary>
    public static Vector2 Handle(Vector2 min, Vector2 max)
    {
        return new Vector2((min.X + max.X) / 2, MathF.Min(min.Y + 1, max.Y));
    }

    /// <summary>The side of the one hand that is on an item in its art, for one held in both; null when both are, or none.</summary>
    /// <inheritdoc cref="Point"/>
    public static BodyRigSide? OnlyHand(BodyRigHuman human, int facing, IReadOnlyCollection<Vector2> points)
    {
        var left = Point(human, facing, true, false, points) != null;
        var right = Point(human, facing, false, false, points) != null;
        return left == right ? null : left ? BodyRigSide.Left : BodyRigSide.Right;
    }

    /// <summary>The angle the long side of some points lies at, in degrees clockwise from level, from -90 up to 90.</summary>
    public static double Axis(IReadOnlyCollection<Vector2> points)
    {
        return Spread(points).Angle;
    }

    /// <summary>The same for an item that is clearly long, and 0 for others, which have no way to lie.</summary>
    /// <remarks>
    /// Whether it is long goes by all of its pixels: by its bounds, the head of an axe would make that as wide as it is long.
    /// But a grip, a magazine or a stock pulls that angle off the barrel. So of that, level or upright, and the diagonals near
    /// it, the one is taken at which the item has the smallest box.
    /// </remarks>
    /// <param name="both">Whether it is held in both hands. Those are drawn level, and others on a diagonal: about as small a box is enough for that.</param>
    public static double LongAxis(IReadOnlyCollection<Vector2> points, bool both = false)
    {
        var (angle, along, across) = Spread(points);
        if (along <= 0 || along < across * LeastLong * LeastLong)
            return 0;

        var (best, area) = (angle, Box(angle).Area * Doubt);
        var steep = Math.Abs(angle) >= Upright;
        for (var turn = -90; turn <= 90; turn += 45)
        {
            var diagonal = turn % 90 != 0;
            var (size, wide) = Box(turn);
            if (steep != (Math.Abs(turn) == 90)
                || Math.Abs(turn - angle) > (diagonal ? DiagonalReach : SquareReach)
                || diagonal && !wide)
            {
                continue;
            }

            if (both ? diagonal : turn == 0)
                size *= Doubt;

            if (size < area || size == area && turn < best)
                (best, area) = (turn, size);
        }

        return best;

        // How large the box around the item is once it is turned back by an angle, and whether that is wider than high.
        (double Area, bool IsWide) Box(double turn)
        {
            var (sin, cos) = Math.SinCos(turn * Math.PI / 180);
            double left = double.MaxValue, right = double.MinValue, top = double.MaxValue, bottom = double.MinValue;
            foreach (var point in points)
            {
                var (x, y) = (point.X * cos + point.Y * sin, point.Y * cos - point.X * sin);
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
            }

            return ((right - left + 1) * (bottom - top + 1), right - left >= bottom - top);
        }
    }

    /// <summary>The angle that points spread most along, and how much they do along and across it, squared.</summary>
    private static (double Angle, double Along, double Across) Spread(IReadOnlyCollection<Vector2> points)
    {
        if (points.Count == 0)
            return default;

        var (x, y) = (points.Average(point => (double) point.X), points.Average(point => (double) point.Y));
        double wide = 0, high = 0, both = 0;
        foreach (var point in points)
        {
            wide += (point.X - x) * (point.X - x);
            high += (point.Y - y) * (point.Y - y);
            both += (point.X - x) * (point.Y - y);
        }

        var angle = Math.Atan2(2 * both, wide - high) / 2 * 180 / Math.PI;
        var more = Math.Sqrt((wide - high) * (wide - high) / 4 + both * both);
        return (angle >= 90 ? angle - 180 : angle, (wide + high) / 2 + more, (wide + high) / 2 - more);
    }

    /// <summary>The pixels of the art that hang together, corners included, and for each pixel which of these it is in, or -1.</summary>
    private static List<List<int>> Pieces(byte[] art, int size, int[] own)
    {
        Array.Fill(own, -1);
        var pieces = new List<List<int>>();
        for (var start = 0; start < own.Length; start++)
        {
            if (own[start] >= 0 || art[start * 4 + 3] <= Solid)
                continue;

            var piece = new List<int>();
            var next = new Stack<int>();
            next.Push(start);
            own[start] = pieces.Count;
            while (next.TryPop(out var at))
            {
                piece.Add(at);
                for (var y = at / size - 1; y <= at / size + 1; y++)
                {
                    for (var x = at % size - 1; x <= at % size + 1; x++)
                    {
                        if (x < 0 || y < 0 || x >= size || y >= size || own[y * size + x] >= 0 || art[(y * size + x) * 4 + 3] <= Solid)
                            continue;

                        own[y * size + x] = pieces.Count;
                        next.Push(y * size + x);
                    }
                }
            }

            pieces.Add(piece);
        }

        return pieces;
    }

    /// <summary>The shortest links that join all pieces: how many pixels are between, and the pixels they join.</summary>
    private static List<(int Gap, int From, int To)> Links(List<List<int>> pieces, int size)
    {
        var links = new List<(int Gap, int From, int To, int A, int B)>();
        for (var a = 0; a < pieces.Count; a++)
        {
            for (var b = 0; b < a; b++)
            {
                var best = (Gap: int.MaxValue, From: 0, To: 0);
                foreach (var from in pieces[a])
                {
                    foreach (var to in pieces[b])
                    {
                        var gap = Math.Max(Math.Abs(from / size - to / size), Math.Abs(from % size - to % size)) - 1;
                        if (gap < best.Gap)
                            best = (gap, from, to);
                    }
                }

                links.Add((best.Gap, best.From, best.To, a, b));
            }
        }

        var joined = Enumerable.Range(0, pieces.Count).ToArray();
        var kept = new List<(int, int, int)>();
        foreach (var (gap, from, to, a, b) in links.OrderBy(link => link.Gap))
        {
            if (joined[a] == joined[b])
                continue;

            var (old, now) = (joined[a], joined[b]);
            for (var i = 0; i < joined.Length; i++)
            {
                if (joined[i] == old)
                    joined[i] = now;
            }

            kept.Add((gap, from, to));
        }

        return kept;
    }

    /// <summary>Where a hand shows on a human, and a pixel around that. One that doesn't show can be taken for where it is behind the body.</summary>
    private static bool[] Around(BodyRigHuman human, int facing, int hand, bool hidden = false)
    {
        return hidden && Array.IndexOf(human.Shown[facing], hand) < 0
            ? Around(at => human.Full[facing][hand][at])
            : Around(at => human.Shown[facing][at] == hand);
    }

    private static bool[] Around(BodyRigHuman human, int facing, int[] parts)
    {
        return Around(at => Array.IndexOf(parts, human.Shown[facing][at]) >= 0);
    }

    private static bool[] Around(Func<int, bool> shows)
    {
        const int frame = BodyRigRules.FrameSize;
        var around = new bool[frame * frame];
        for (var i = 0; i < around.Length; i++)
        {
            if (!shows(i))
                continue;

            for (var y = Math.Max(0, i / frame - 1); y <= Math.Min(frame - 1, i / frame + 1); y++)
            {
                for (var x = Math.Max(0, i % frame - 1); x <= Math.Min(frame - 1, i % frame + 1); x++)
                {
                    around[y * frame + x] = true;
                }
            }
        }

        return around;
    }

    private static bool On(bool[] hand, int x, int y, int size)
    {
        const int frame = BodyRigRules.FrameSize;
        var edge = (size - frame) / 2;
        return x >= edge && y >= edge && x < edge + frame && y < edge + frame && hand[(y - edge) * frame + x - edge];
    }

    private static bool IsUnderHand(bool[][] hands, int from, int to, int size)
    {
        const int frame = BodyRigRules.FrameSize;
        var edge = (size - frame) / 2;
        var (y, x) = (from / size, from % size);
        var (down, right) = (to / size - y, to % size - x);
        var steps = Math.Max(Math.Abs(down), Math.Abs(right));
        var on = new int[hands.Length];
        var between = 0;
        for (var i = 1; i < steps; i++)
        {
            var at = new Vector2i((int) Math.Round(x + right * i / (double) steps), (int) Math.Round(y + down * i / (double) steps));
            if (at.X < edge || at.Y < edge || at.X >= edge + frame || at.Y >= edge + frame)
                continue;

            between++;
            for (var h = 0; h < hands.Length; h++)
            {
                on[h] += On(hands[h], at.X, at.Y, size) ? 1 : 0;
            }
        }

        return between > 0 && on.Max() >= OnHand * between;
    }

    /// <summary>
    /// Lays pixels from both ends of a gap across it, each end's up to the middle, no thicker than the thinner end. It is
    /// worked along the longer way: for a steep gap rows are columns.
    /// </summary>
    private static void Bridge(int[] own, int size, int from, int to, byte[] closed, bool[] added)
    {
        var steep = Math.Abs(to / size - from / size) > Math.Abs(to % size - from % size);
        int At(int across, int along) => steep ? along * size + across : across * size + along;
        (int Across, int Along) Of(int pixel) => steep ? (pixel % size, pixel / size) : (pixel / size, pixel % size);

        var (start, end) = (Of(from), Of(to));
        if (start.Along > end.Along)
            (start, end) = (end, start);

        // How far the weapon goes on across at an end.
        (int Low, int High) Run((int Across, int Along) at)
        {
            var (low, high) = (at.Across, at.Across);
            while (low > 0 && own[At(low - 1, at.Along)] >= 0)
            {
                low--;
            }

            while (high < size - 1 && own[At(high + 1, at.Along)] >= 0)
            {
                high++;
            }

            return (low, high);
        }

        var (a, b) = (Run(start), Run(end));
        var thick = Math.Min(MaxThick, Math.Min(a.High - a.Low, b.High - b.Low) + 1);

        // The pixels of an end that lie nearest to the other's.
        int Pick((int Low, int High) run, double toward)
        {
            return Math.Min(Math.Max(run.Low, (int) Math.Round(toward - (thick - 1) / 2.0)), run.High - thick + 1);
        }

        var (middleA, middleB) = ((a.Low + a.High) / 2.0, (b.Low + b.High) / 2.0);
        var first = Pick(a, a.High - a.Low >= b.High - b.Low ? middleB : middleA);
        var last = Pick(b, b.High - b.Low >= a.High - a.Low ? middleA : middleB);
        for (var along = start.Along + 1; along < end.Along; along++)
        {
            var way = (along - start.Along) / (double) (end.Along - start.Along);
            var low = (int) Math.Floor(first + (last - first) * way + 0.5);
            for (var k = 0; k < thick; k++)
            {
                if (low + k < 0 || low + k >= size || own[At(low + k, along)] >= 0)
                    continue;

                Array.Copy(closed, 4 * (way <= 0.5 ? At(first + k, start.Along) : At(last + k, end.Along)), closed, 4 * At(low + k, along), 4);
                added[At(low + k, along)] = true;
            }
        }
    }

    /// <summary>Where two pieces face each other along the weapon's length, fills all between them that a hand covered.</summary>
    private static void Fill(int[] own, int size, bool[][] hands, byte[] closed, bool[] added)
    {
        var points = new List<Vector2>();
        for (var i = 0; i < own.Length; i++)
        {
            if (own[i] >= 0)
                points.Add(new Vector2(i % size, i / size));
        }

        var axis = Axis(points);
        var (right, down) = Math.Abs(axis) < Slant ? (1, 0)
            : axis is >= Slant and < 90 - Slant ? (1, 1)
            : axis is > Slant - 90 and <= -Slant ? (1, -1)
            : (0, 1);
        for (var i = 0; i < own.Length; i++)
        {
            if (own[i] < 0)
                continue;

            var gap = new List<int>();
            for (var n = 1; n <= MaxGap + 1; n++)
            {
                var (x, y) = (i % size + right * n, i / size + down * n);
                if (x < 0 || y < 0 || x >= size || y >= size)
                    break;

                var at = y * size + x;
                if (own[at] < 0)
                {
                    gap.Add(at);
                    continue;
                }

                if (own[at] != own[i] && gap.Count > 0
                    && gap.Count(pixel => Array.Exists(hands, hand => On(hand, pixel % size, pixel / size, size))) >= OnHand * gap.Count)
                {
                    for (var k = 0; k < gap.Count; k++)
                    {
                        if (added[gap[k]])
                            continue;

                        Array.Copy(closed, 4 * (k < gap.Count / 2.0 ? i : at), closed, 4 * gap[k], 4);
                        added[gap[k]] = true;
                    }
                }

                break;
            }
        }
    }
}
