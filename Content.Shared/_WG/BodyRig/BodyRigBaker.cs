using System.Linq;

namespace Content.Shared._WG.BodyRig;

/// <summary>A body drawn out for the sprite: three composites, what loops over them, a mask per part and a clothing map per warped slot.</summary>
public sealed class BodyRigBaked
{
    public int Canvas;

    /// <summary>Sheets (as a part's) of the parts behind everything, of the body under clothing, and over clothing.</summary>
    public byte[] Behind = Array.Empty<byte>();

    public byte[] Body = Array.Empty<byte>();

    public byte[] Front = Array.Empty<byte>();

    /// <summary>The parts of the body that loop.</summary>
    public List<BodyRigLooped> Looped = new();

    /// <summary>What is drawn over each depth's composite, which only goes as far as the first looping part.</summary>
    public readonly List<BodyRigSlice> Slices = new();

    /// <summary>Per showing part with a role: white where that part is what shows.</summary>
    public readonly Dictionary<int, byte[]> Masks = new();

    /// <summary>Per entry of <see cref="BodyRigRules.WarpedSlots"/>: its displacement map sheet.</summary>
    public byte[][] Maps = Array.Empty<byte[]>();

    /// <summary>
    /// The maps for garments too short to wrap around parts, which leave the legs on those parts bare; null for a slot
    /// that wraps around none.
    /// </summary>
    public byte[]?[] ShortMaps = Array.Empty<byte[]?>();

    /// <summary>
    /// Per pixel of a sheet the tone a wrapped part has there, as <see cref="BodyRigFabric"/> gives it; null for a slot
    /// that wraps around none. The maps leave such parts bare: what is wrapped around them depends on the garment.
    /// </summary>
    public byte[]?[] Tones = Array.Empty<byte[]?>();

    /// <summary>The displacement map sheet of the flames.</summary>
    public byte[] Fire = Array.Empty<byte>();

    /// <summary>How many garment pixels one canvas pixel is: 1, or 2 on a 64 canvas.</summary>
    public int Scale => Canvas / BodyRigRules.FrameSize;
}

/// <summary>
/// Turns a body into what the sprite draws. The clothing maps grew from build_map in Tools/_WG/BodyRig/rig.py; see
/// Docs/_WG/BodyRig/DESIGN.md, "Making a map".
/// </summary>
public static class BodyRigBaker
{
    /// <summary>How far a part that isn't the first to wear a human part's clothing wears cloth beyond that human part, in a slot with none for it.</summary>
    public const int ExtraReach = 1;

    /// <summary>How far each of several parts wearing the same cloth (a second pair of arms) wears what hangs loose of it.</summary>
    public const int SharedReach = 3;

    /// <summary>A part takes the other side's cloth when less of it than this finds its own, as a far leg's is hidden in a side view.</summary>
    private const double MinFound = 0.75;

    /// <summary>How far to look for cloth when the pixel a part should wear is hidden behind another human part.</summary>
    public const int InpaintReach = 4;

    private const int Frame = BodyRigRules.FrameSize;

    /// <param name="frame">The frame of an animation the body is in, in which nothing loops; null while it stands.</param>
    public static BodyRigBaked Bake(BodyRigData rig, BodyRigHuman human, ulong present, BodyRigFrame? frame = null)
    {
        var looped = BodyRigLoops.Of(rig);
        var steady = BodyRigLoops.Steady(rig, looped, frame);
        if (frame != null)
            rig = BodyRigPose.Apply(rig, frame);

        var canvas = rig.Canvas;
        var baked = new BodyRigBaked
        {
            Canvas = canvas,
            Looped = looped,
            Maps = new byte[BodyRigRules.WarpedSlots.Length][],
            ShortMaps = new byte[]?[BodyRigRules.WarpedSlots.Length],
            Tones = new byte[]?[BodyRigRules.WarpedSlots.Length],
            Fire = new byte[BodyRigRules.SheetBytes(canvas)],
        };

        for (var s = 0; s < baked.Maps.Length; s++)
        {
            baked.Maps[s] = new byte[BodyRigRules.SheetBytes(canvas)];
            if (!BodyRigRules.Wraps(rig, s))
                continue;

            baked.ShortMaps[s] = new byte[BodyRigRules.SheetBytes(canvas)];
            baked.Tones[s] = new byte[BodyRigRules.SheetBytes(canvas) / 4];
        }

        var showing = BodyRigRules.Showing(rig, present);
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (showing[i] && rig.Parts[i].Kind != BodyRigKind.None)
                baked.Masks[i] = new byte[BodyRigRules.SheetBytes(canvas)];
        }

        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var behind = Ordered(rig, showing, f, BodyRigDepth.Behind);
            var body = Ordered(rig, showing, f, BodyRigDepth.Body);
            var front = Ordered(rig, showing, f, BodyRigDepth.Front);
            var stack = new List<int>(behind);
            stack.AddRange(body);
            stack.AddRange(front);
            var top = Owners(rig, stack, f);
            for (var i = 0; i < top.Length; i++)
            {
                if (top[i] < 0 || !baked.Masks.TryGetValue(top[i], out var mask))
                    continue;

                var at = BodyRigRules.PixelIndex(canvas, f, i % canvas, i / canvas);
                mask[at] = mask[at + 1] = mask[at + 2] = mask[at + 3] = 255;
            }

            BuildMaps(steady, human, body, f, baked);
            BodyRigFire.Map(rig, human, showing, f, baked.Fire);
        }

        Draw(rig, showing, frame == null, baked);
        return baked;
    }

    /// <summary>Draws each run of parts, and those that loop in each of their steps.</summary>
    private static void Draw(BodyRigData rig, bool[] showing, bool steps, BodyRigBaked baked)
    {
        var moved = new Dictionary<BodyRigFrame, BodyRigData>();
        foreach (var slice in BodyRigLoops.Slices(rig, baked.Looped, showing))
        {
            var first = new byte[BodyRigRules.SheetBytes(rig.Canvas)];
            slice.Sheets.Add(first);
            for (var f = 0; f < BodyRigRules.Facings; f++)
            {
                Composite(rig, slice.Parts[f], f, first);
                if (!steps || slice.Owner[f] < 0)
                    continue;

                var looped = baked.Looped[slice.Owner[f]];
                for (var step = 1; step < looped.Steps; step++)
                {
                    if (slice.Sheets.Count <= step)
                        slice.Sheets.Add(new byte[first.Length]);

                    var frame = looped.Frames[step - 1];
                    if (!moved.TryGetValue(frame, out var posed))
                        moved[frame] = posed = BodyRigPose.Apply(rig, frame);

                    Composite(posed, slice.Parts[f], f, slice.Sheets[step]);
                }
            }

            switch (slice.Index, slice.Depth)
            {
                case (0, BodyRigDepth.Behind):
                    baked.Behind = first;
                    break;
                case (0, BodyRigDepth.Body):
                    baked.Body = first;
                    break;
                case (0, _):
                    baked.Front = first;
                    break;
                default:
                    baked.Slices.Add(slice);
                    break;
            }
        }
    }

    /// <summary>The showing parts at a depth in a facing, back to front.</summary>
    public static List<int> Ordered(BodyRigData rig, bool[] showing, int facing, BodyRigDepth depth)
    {
        var parts = new List<int>();
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (showing[i] && rig.Parts[i].Depth[facing] == depth)
                parts.Add(i);
        }

        parts.Sort((a, b) =>
        {
            var order = rig.Parts[a].Order[facing].CompareTo(rig.Parts[b].Order[facing]);
            return order != 0 ? order : a.CompareTo(b);
        });

        return parts;
    }

    /// <summary>Per canvas pixel, which of the parts (drawn in order) is on top, -1 for none.</summary>
    private static int[] Owners(BodyRigData rig, List<int> parts, int facing)
    {
        var canvas = rig.Canvas;
        var owners = new int[canvas * canvas];
        Array.Fill(owners, -1);
        foreach (var part in parts)
        {
            for (var y = 0; y < canvas; y++)
            {
                for (var x = 0; x < canvas; x++)
                {
                    if (BodyRigRules.Opaque(rig.Parts[part], canvas, facing, x, y))
                        owners[y * canvas + x] = part;
                }
            }
        }

        return owners;
    }

    /// <summary>Draws the parts in order over one facing of a sheet, straight alpha.</summary>
    public static void Composite(BodyRigData rig, List<int> parts, int facing, byte[] sheet)
    {
        var canvas = rig.Canvas;
        foreach (var index in parts)
        {
            var pixels = rig.Parts[index].Pixels;
            for (var y = 0; y < canvas; y++)
            {
                for (var x = 0; x < canvas; x++)
                {
                    var at = BodyRigRules.PixelIndex(canvas, facing, x, y);
                    var sa = pixels[at + 3] / 255.0;
                    if (sa <= 0)
                        continue;

                    var da = sheet[at + 3] / 255.0;
                    var a = sa + da * (1 - sa);
                    for (var c = 0; c < 3; c++)
                    {
                        var value = (pixels[at + c] * sa + sheet[at + c] * da * (1 - sa)) / a;
                        sheet[at + c] = (byte) Math.Clamp((int) Math.Round(value), 0, 255);
                    }

                    sheet[at + 3] = (byte) Math.Clamp((int) Math.Round(a * 255), 0, 255);
                }
            }
        }
    }

    private static void BuildMaps(BodyRigData rig, BodyRigHuman human, List<int> order, int facing, BodyRigBaked baked)
    {
        var canvas = rig.Canvas;
        var scale = baked.Scale;
        var size = canvas * canvas;

        // The distance from every canvas pixel to each part's pixels that the slot sees. Kept from slot to slot, as
        // they are mostly the same.
        List<int> kept = new();
        var shown = Array.Empty<int>();
        var near = Array.Empty<BodyRigDistance.Field>();

        void Keep(List<int> seen, int slot)
        {
            var owners = Owners(rig, seen, facing);
            Hang(rig, seen, facing, slot, owners);
            if (kept.SequenceEqual(seen) && shown.SequenceEqual(owners))
                return;

            (kept, shown) = (seen, owners);
            near = new BodyRigDistance.Field[kept.Count];
            for (var k = 0; k < kept.Count; k++)
            {
                var mask = new bool[size];
                for (var i = 0; i < size; i++)
                {
                    mask[i] = shown[i] == kept[k];
                }

                near[k] = BodyRigDistance.Compute(mask, canvas, canvas);
            }
        }

        // Each part's silhouette fitted to a human part's; kept, as most parts wear the same one in every slot.
        var made = new Dictionary<(int, BodyRigWear), (int[] X, int[] Y)?>();

        (int[] X, int[] Y)? FitTo(int index, BodyRigWear wear)
        {
            if (made.TryGetValue((index, wear), out var known))
                return known;

            var part = rig.Parts[index];
            var target = new bool[size];
            for (var i = 0; i < size; i++)
            {
                target[i] = BodyRigRules.Opaque(part, canvas, facing, i % canvas, i / canvas);
            }

            var source = new bool[size];
            var humanMask = human.Full[facing][(int) wear - 1];
            for (var y = 0; y < Frame; y++)
            {
                for (var x = 0; x < Frame; x++)
                {
                    source[(y + rig.FrameY) * canvas + x + rig.FrameX] = humanMask[y * Frame + x];
                }
            }

            return made[(index, wear)] = Fit(target, source, canvas);
        }

        for (var s = 0; s < BodyRigRules.WarpedSlots.Length; s++)
        {
            // Clothing goes over a part under it as if it weren't there.
            Keep(order.FindAll(index => rig.Parts[index].Wears[s] != BodyRigWear.Under), s);
            var byIndex = new List<int>(kept);
            byIndex.Sort();

            // The first part wearing a human part has all cloth near it, unless several share what the slot has for
            // it: each then wears as much as the others.
            var first = new bool[kept.Count];
            var shared = new bool[kept.Count];
            var taken = new HashSet<BodyRigWear>();
            foreach (var index in byIndex)
            {
                var wear = rig.Parts[index].Wears[s];
                if (!BodyRigRules.IsHuman(wear))
                    continue;

                var k = kept.IndexOf(index);
                first[k] = taken.Add(wear);
                shared[k] = BodyRigRules.Covers(s, wear) && kept.FindAll(other => rig.Parts[other].Wears[s] == wear).Count > 1;
            }

            // Every pixel goes to the nearest part within its reach: one wearing nothing keeps only its own pixels
            // (so clothing is cut away there), as does one that is wrapped.
            var claim = new int[size];
            var best = new double[size];
            Array.Fill(claim, -1);
            Array.Fill(best, double.PositiveInfinity);
            for (var k = 0; k < kept.Count; k++)
            {
                double reach = 0;
                if (shared[k])
                    reach = SharedReach;
                else if (first[k])
                    reach = double.PositiveInfinity;

                for (var i = 0; i < size; i++)
                {
                    var distance = near[k].Distance(i % canvas, i / canvas);
                    if (distance <= reach && distance < best[i])
                    {
                        claim[i] = k;
                        best[i] = distance;
                    }
                }
            }

            for (var k = 0; k < kept.Count; k++)
            {
                var worn = rig.Parts[kept[k]].Wears[s];
                if (BodyRigRules.IsHuman(worn))
                {
                    var loose = first[k] || shared[k];
                    var cloth = Sample(k, worn, loose);
                    var other = BodyRigRules.OtherSide(worn);
                    if (loose && other != worn && BodyRigRules.Covers(s, worn) && Found(k, cloth) < MinFound)
                    {
                        var borrowed = Sample(k, other, true);
                        if (Found(k, borrowed) > Found(k, cloth))
                            cloth = borrowed;
                    }

                    Write(cloth, baked.Maps[s]);
                    if (baked.ShortMaps[s] is { } map && !BelowWrapped(kept[k], s))
                        Write(cloth, map);
                }
                else if (worn == BodyRigWear.Wrap && BodyRigRules.Covers(s, worn))
                {
                    BodyRigFabric.Shade(rig, kept, k, shown, facing, baked.Tones[s]!);
                }
            }

            // What a part wears of a human part: for each pixel it claims, the garment pixel, and whether that is
            // cloth that shows there on a human, or the nearest to it that does.
            Dictionary<int, (int Pixel, bool Exact)> Sample(int k, BodyRigWear wear, bool loose)
            {
                var cloth = new Dictionary<int, (int, bool)>();
                if (FitTo(kept[k], wear) is not { } fitted)
                    return cloth;

                var p = (int) wear - 1;
                var humanNear = human.Near[facing][p];
                var cell = human.Cell[facing];
                for (var i = 0; i < size; i++)
                {
                    if (claim[i] != k)
                        continue;

                    var sx = fitted.X[i] - rig.FrameX;
                    var sy = fitted.Y[i] - rig.FrameY;
                    if (sx is < 0 or >= Frame || sy is < 0 or >= Frame)
                        continue;

                    var at = sy * Frame + sx;
                    if (!loose)
                    {
                        if (humanNear.Distance(sx, sy) <= ExtraReach && cell[at] == p)
                            cloth[i] = (at, true);
                    }
                    else if (cell[at] == p)
                    {
                        cloth[i] = (at, true);
                    }
                    else if (human.Full[facing][p][at] && humanNear.Distance(sx, sy) <= InpaintReach)
                    {
                        // The cloth this pixel should wear is hidden behind another human part (a sleeve over the
                        // chest in a side view): take the nearest cloth of this part that does show.
                        cloth[i] = (humanNear.Nearest[at], false);
                    }
                }

                return cloth;
            }

            // How much of a part's own pixels found the cloth they should wear.
            double Found(int k, Dictionary<int, (int Pixel, bool Exact)> cloth)
            {
                int own = 0, found = 0;
                for (var i = 0; i < size; i++)
                {
                    if (shown[i] != kept[k])
                        continue;

                    own++;
                    if (cloth.TryGetValue(i, out var worn) && worn.Exact)
                        found++;
                }

                return own == 0 ? 1 : (double) found / own;
            }

            void Write(Dictionary<int, (int Pixel, bool Exact)> cloth, byte[] map)
            {
                foreach (var (i, (at, _)) in cloth)
                {
                    var x = i % canvas;
                    var y = i / canvas;
                    var o = BodyRigRules.PixelIndex(canvas, facing, x, y);
                    map[o] = (byte) (128 + at % Frame - x / scale);
                    map[o + 1] = (byte) (128 + at / Frame - y / scale);
                    map[o + 3] = 255;
                }
            }
        }

        // A limb that hangs from a wrapped part: a hem that doesn't reach around that part doesn't reach its limbs.
        bool BelowWrapped(int index, int slot)
        {
            var steps = rig.Parts.Count;
            for (var at = rig.Parts[index].Parent; at >= 0 && steps-- > 0; at = rig.Parts[at].Parent)
            {
                if (rig.Parts[at].Wears[slot] == BodyRigWear.Wrap)
                    return rig.Parts[index].Wears[slot] is BodyRigWear.RLeg or BodyRigWear.LLeg or BodyRigWear.RFoot or BodyRigWear.LFoot;
            }

            return false;
        }
    }

    /// <summary>
    /// Has clothing hang over a segment from the limb it is drawn on rather than be cut away by it: where both are, the
    /// pixel is the limb's.
    /// </summary>
    private static void Hang(BodyRigData rig, List<int> parts, int facing, int slot, int[] owners)
    {
        foreach (var index in parts)
        {
            if (rig.Parts[index].Kind != BodyRigKind.Segment)
                continue;

            var bearer = BodyRigRules.Bearer(rig, index);
            if (bearer < 0 || !parts.Contains(bearer)
                || !BodyRigRules.IsHuman(rig.Parts[bearer].Wears[slot]) || !BodyRigRules.Covers(slot, rig.Parts[bearer].Wears[slot]))
            {
                continue;
            }

            for (var i = 0; i < owners.Length; i++)
            {
                if (owners[i] == index && BodyRigRules.Opaque(rig.Parts[bearer], rig.Canvas, facing, i % rig.Canvas, i / rig.Canvas))
                    owners[i] = bearer;
            }
        }
    }

    /// <summary>
    /// For every pixel, the pixel of <paramref name="source"/> it wears when that silhouette is reshaped into
    /// <paramref name="target"/>: rows are spread over rows and each row's span over the matching span; outside the
    /// silhouette a pixel keeps its distance from the edge. Null when either is empty.
    /// </summary>
    public static (int[] X, int[] Y)? Fit(bool[] target, bool[] source, int size)
    {
        if (Rows(target, size) is not { } t || Rows(source, size) is not { } s)
            return null;

        var xs = new int[size * size];
        var ys = new int[size * size];
        for (var y = 0; y < size; y++)
        {
            var row = Math.Clamp(y, t.Top, t.Bottom);
            var sourceRow = Spread(row, t.Top, t.Bottom, s.Top, s.Bottom);
            for (var x = 0; x < size; x++)
            {
                var column = Math.Clamp(x, t.First[row], t.Last[row]);
                var sourceColumn = Spread(column, t.First[row], t.Last[row], s.First[sourceRow], s.Last[sourceRow]);
                xs[y * size + x] = sourceColumn + x - column;
                ys[y * size + x] = sourceRow + y - row;
            }
        }

        return (xs, ys);
    }

    private readonly record struct RowSpans(int Top, int Bottom, int[] First, int[] Last);

    /// <summary>Each row's first and last column, with empty rows inside the silhouette taking the nearest row's.</summary>
    private static RowSpans? Rows(bool[] mask, int size)
    {
        var filled = new List<int>();
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (!mask[y * size + x])
                    continue;

                filled.Add(y);
                break;
            }
        }

        if (filled.Count == 0)
            return null;

        var first = new int[size];
        var last = new int[size];
        int top = filled[0], bottom = filled[^1];
        for (var y = top; y <= bottom; y++)
        {
            var row = filled[0];
            foreach (var candidate in filled)
            {
                if (Math.Abs(candidate - y) < Math.Abs(row - y))
                    row = candidate;
            }

            first[y] = -1;
            for (var x = 0; x < size; x++)
            {
                if (!mask[row * size + x])
                    continue;

                if (first[y] < 0)
                    first[y] = x;

                last[y] = x;
            }
        }

        return new RowSpans(top, bottom, first, last);
    }

    /// <summary>Where a position in start..end falls in sourceStart..sourceEnd, ends meeting ends.</summary>
    private static int Spread(int position, int start, int end, int sourceStart, int sourceEnd)
    {
        if (end == start)
            return (int) Math.Floor((sourceStart + sourceEnd) / 2.0);

        return sourceStart + (int) Math.Floor((double) ((position - start) * (sourceEnd - sourceStart)) / (end - start) + 0.5);
    }
}
