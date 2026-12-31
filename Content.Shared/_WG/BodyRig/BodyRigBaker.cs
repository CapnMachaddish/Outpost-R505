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

    /// <summary>The standing body with only what of its looping parts shows in every step, which its frames start from too.</summary>
    public BodyRigData Steady = default!;

    /// <summary>What shows of each of them, by step and facing.</summary>
    public List<UIBox2i?[][]> Reach = new();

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

    /// <summary>
    /// Per pixel of a sheet where on another side of the garment its cloth is, as <see cref="BodyRigFabric.Paint"/> reads
    /// it; null for a slot whose cloth all comes from the side it is seen from. The maps leave such pixels bare.
    /// </summary>
    public ushort[]?[] Sides = Array.Empty<ushort[]?>();

    /// <summary>The displacement map sheet of the flames.</summary>
    public byte[] Fire = Array.Empty<byte>();

    /// <summary>How many garment pixels one canvas pixel is: 1, or 2 on a 64 canvas.</summary>
    public int Scale => Canvas / BodyRigRules.FrameSize;
}

/// <summary>What of a body is drawn out: the maps of a slot only once something is worn there.</summary>
[Flags]
public enum BodyRigDrawn : byte
{
    None = 0,

    /// <summary>The composites and what loops over them.</summary>
    Body = 1,

    /// <summary>The map of the flames.</summary>
    Fire = 2,

    /// <summary>The masks of the parts.</summary>
    Masks = 4,

    /// <summary>The maps of the first of <see cref="BodyRigRules.WarpedSlots"/>; the others come after it.</summary>
    FirstSlot = 16,

    Slots = 15 * FirstSlot,

    All = Body | Fire | Masks | Slots,
}

/// <summary>
/// Turns a body into what the sprite draws. It changes nothing of what it is given, so it may run on any thread. The clothing maps grew from build_map in Tools/_WG/BodyRig/rig.py; see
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

    /// <summary>A pixel that found no cloth.</summary>
    private const int None = -1;

    /// <param name="frame">The frame of an animation the body is in, in which nothing loops; null while it stands.</param>
    /// <param name="standing">What the same body baked to as it stands, if that is known: its frames share some of it.</param>
    /// <param name="drawn">What to draw out. The rest stays empty.</param>
    public static BodyRigBaked Bake(
        BodyRigData rig,
        BodyRigHuman human,
        ulong present,
        BodyRigFrame? frame = null,
        BodyRigBaked? standing = null,
        BodyRigDrawn drawn = BodyRigDrawn.All)
    {
        var looped = standing?.Looped ?? BodyRigLoops.Of(rig);
        var rests = standing?.Steady ?? BodyRigLoops.Steady(rig, looped);
        var steady = rests;
        if (frame != null)
        {
            var posed = BodyRigPose.Apply(rig, frame);
            steady = BodyRigLoops.Steady(rig, looped, rests, frame, posed);
            rig = posed;
        }

        var canvas = rig.Canvas;
        var baked = new BodyRigBaked
        {
            Canvas = canvas,
            Looped = looped,
            Steady = rests,
            Maps = new byte[BodyRigRules.WarpedSlots.Length][],
            ShortMaps = new byte[]?[BodyRigRules.WarpedSlots.Length],
            Tones = new byte[]?[BodyRigRules.WarpedSlots.Length],
            Sides = new ushort[]?[BodyRigRules.WarpedSlots.Length],
            Fire = (drawn & BodyRigDrawn.Fire) != 0 ? new byte[BodyRigRules.SheetBytes(canvas)] : Array.Empty<byte>(),
        };

        for (var s = 0; s < baked.Maps.Length; s++)
        {
            baked.Maps[s] = Array.Empty<byte>();
            if (!drawn.HasSlot(s))
                continue;

            baked.Maps[s] = new byte[BodyRigRules.SheetBytes(canvas)];
            if (!BodyRigRules.Wraps(rig, s))
                continue;

            baked.ShortMaps[s] = new byte[BodyRigRules.SheetBytes(canvas)];
            baked.Tones[s] = new byte[BodyRigRules.SheetBytes(canvas) / 4];
        }

        var showing = BodyRigRules.Showing(rig, present);
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if ((drawn & BodyRigDrawn.Masks) != 0 && showing[i] && rig.Parts[i].Kind != BodyRigKind.None)
                baked.Masks[i] = new byte[BodyRigRules.SheetBytes(canvas)];
        }

        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (baked.Masks.Count > 0)
                Mask(rig, showing, f, baked);

            if ((drawn & BodyRigDrawn.Slots) != 0)
                BuildMaps(steady, human, Ordered(rig, showing, f, BodyRigDepth.Body), f, baked, drawn);

            if (baked.Fire.Length > 0)
                BodyRigFire.Map(rig, human, showing, f, baked.Fire);
        }

        if ((drawn & BodyRigDrawn.Body) != 0)
            Draw(rig, showing, frame == null, baked);

        return baked;
    }

    /// <summary>Whether the maps of one of <see cref="BodyRigRules.WarpedSlots"/> are among what is drawn.</summary>
    public static bool HasSlot(this BodyRigDrawn drawn, int slot)
    {
        return (drawn & SlotOf(slot)) != 0;
    }

    /// <summary>The maps of one of <see cref="BodyRigRules.WarpedSlots"/>.</summary>
    public static BodyRigDrawn SlotOf(int slot)
    {
        return (BodyRigDrawn) ((int) BodyRigDrawn.FirstSlot << slot);
    }

    /// <summary>Marks where each part is what shows in a facing.</summary>
    private static void Mask(BodyRigData rig, bool[] showing, int facing, BodyRigBaked baked)
    {
        var canvas = rig.Canvas;
        var stack = new List<int>();
        foreach (var depth in Enum.GetValues<BodyRigDepth>())
        {
            stack.AddRange(Ordered(rig, showing, facing, depth));
        }

        var top = Owners(rig, stack, facing);
        for (var i = 0; i < top.Length; i++)
        {
            if (top[i] < 0 || !baked.Masks.TryGetValue(top[i], out var mask))
                continue;

            var at = BodyRigRules.PixelIndex(canvas, facing, i % canvas, i / canvas);
            mask[at] = mask[at + 1] = mask[at + 2] = mask[at + 3] = 255;
        }
    }

    /// <summary>Per pixel of a sheet, the part that shows there plus one; 0 for none, and for a decoration, which nothing is on.</summary>
    public static byte[] Owners(BodyRigData rig, bool[] showing)
    {
        var owners = new byte[BodyRigRules.SheetBytes(rig.Canvas) / 4];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var stack = new List<int>();
            foreach (var depth in Enum.GetValues<BodyRigDepth>())
            {
                stack.AddRange(Ordered(rig, showing, f, depth));
            }

            var top = Owners(rig, stack, f);
            for (var i = 0; i < top.Length; i++)
            {
                if (top[i] >= 0 && rig.Parts[top[i]].Kind != BodyRigKind.None)
                    owners[BodyRigRules.PixelIndex(rig.Canvas, f, i % rig.Canvas, i / rig.Canvas) / 4] = (byte) (top[i] + 1);
            }
        }

        return owners;
    }

    /// <summary>Draws each run of parts, and those that loop in each of their steps.</summary>
    private static void Draw(BodyRigData rig, bool[] showing, bool steps, BodyRigBaked baked)
    {
        var moved = new Dictionary<BodyRigFrame, BodyRigData>();
        if (steps)
            baked.Reach = baked.Looped.ConvertAll(looped => Enumerable.Range(0, looped.Steps).Select(_ => new UIBox2i?[BodyRigRules.Facings]).ToArray());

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

                var reach = baked.Reach[slice.Owner[f]];
                for (var step = 0; step < looped.Steps; step++)
                {
                    reach[step][f] = BodyRigLoops.Union(reach[step][f], BodyRigLoops.Bounds(slice.Sheets[step], rig.Canvas, f));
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
    /// <param name="solids">Silhouettes of the parts in the facing, by part, where they were made already.</param>
    private static int[] Owners(BodyRigData rig, List<int> parts, int facing, bool[]?[]? solids = null)
    {
        var owners = new int[rig.Canvas * rig.Canvas];
        Array.Fill(owners, -1);
        foreach (var part in parts)
        {
            var solid = solids == null ? Silhouette(rig, part, facing) : solids[part] ??= Silhouette(rig, part, facing);
            for (var i = 0; i < owners.Length; i++)
            {
                if (solid[i])
                    owners[i] = part;
            }
        }

        return owners;
    }

    /// <summary>Per canvas pixel, whether a part shows anything there (<see cref="BodyRigRules.Opaque"/>).</summary>
    private static bool[] Silhouette(BodyRigData rig, int part, int facing)
    {
        var solid = new bool[rig.Canvas * rig.Canvas];
        AddSilhouette(rig, part, facing, solid);
        return solid;
    }

    /// <summary>Marks where a part shows anything in a facing.</summary>
    public static void AddSilhouette(BodyRigData rig, int part, int facing, bool[] solid)
    {
        var canvas = rig.Canvas;
        var pixels = rig.Parts[part].Pixels;
        for (var y = 0; y < canvas; y++)
        {
            var at = BodyRigRules.PixelIndex(canvas, facing, 0, y) + 3;
            var row = y * canvas;
            for (var x = 0; x < canvas; x++, at += 4)
            {
                if (pixels[at] > 0)
                    solid[row + x] = true;
            }
        }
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
                var at = BodyRigRules.PixelIndex(canvas, facing, 0, y);
                for (var x = 0; x < canvas; x++, at += 4)
                {
                    if (pixels[at + 3] == 0)
                        continue;

                    if (pixels[at + 3] == byte.MaxValue || sheet[at + 3] == 0)
                    {
                        Array.Copy(pixels, at, sheet, at, 4);
                        continue;
                    }

                    var sa = pixels[at + 3] / 255.0;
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

    private static void BuildMaps(BodyRigData rig, BodyRigHuman human, List<int> order, int facing, BodyRigBaked baked, BodyRigDrawn drawn)
    {
        var canvas = rig.Canvas;
        var scale = baked.Scale;
        var size = canvas * canvas;
        var solids = new bool[]?[rig.Parts.Count];

        // For the parts that wear cloth beyond their own pixels, the squared distance from every canvas pixel to what shows of
        // them. Kept from slot to slot, as most show the same in all.
        var near = new (bool[] Shown, int[] Squared)?[rig.Parts.Count];

        int[] Near(int[] shown, int part)
        {
            var mask = new bool[size];
            for (var i = 0; i < size; i++)
            {
                mask[i] = shown[i] == part;
            }

            if (near[part] is not { } known || !known.Shown.AsSpan().SequenceEqual(mask))
                near[part] = known = (mask, BodyRigDistance.Compute(mask, canvas, canvas).Squared);

            return known.Squared;
        }

        // Each part's silhouette fitted to a human part's; kept, as most parts wear the same one in every slot.
        var made = new Dictionary<(int, BodyRigWear, (int, int)), (int[] X, int[] Y)?>();

        // Fitted to the human part as it is seen from the side the cloth is from, turned as the cloth is.
        (int[] X, int[] Y)? FitTo(int index, BodyRigWear wear, int slot)
        {
            var side = rig.Parts[index].Cloth.Of(slot, facing);
            if (made.TryGetValue((index, wear, side), out var known))
                return known;

            var (from, turn) = side;
            var source = new bool[size];
            var humanMask = human.Full[from][(int) wear - 1];
            for (var y = 0; y < Frame; y++)
            {
                for (var x = 0; x < Frame; x++)
                {
                    source[(y + rig.FrameY) * canvas + x + rig.FrameX] = humanMask[Unturned(x, y, turn)];
                }
            }

            return made[(index, wear, side)] = Fit(solids[index]!, source, canvas);
        }

        for (var s = 0; s < BodyRigRules.WarpedSlots.Length; s++)
        {
            if (!drawn.HasSlot(s))
                continue;

            // Clothing goes over a part under it as if it weren't there.
            var kept = order.FindAll(index => rig.Parts[index].Wears[s] != BodyRigWear.Under);
            var shown = Owners(rig, kept, facing, solids);
            Hang(rig, kept, facing, s, shown);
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

            // Every pixel goes to the part that shows there, or else to the nearest within its reach: one wearing nothing
            // keeps only its own pixels (so clothing is cut away there), as does one that is wrapped.
            var places = new int[rig.Parts.Count];
            for (var k = 0; k < kept.Count; k++)
            {
                places[kept[k]] = k;
            }

            var claim = new int[size];
            var best = new int[size];
            for (var i = 0; i < size; i++)
            {
                (claim[i], best[i]) = shown[i] >= 0 ? (places[shown[i]], 0) : (-1, int.MaxValue);
            }

            for (var k = 0; k < kept.Count; k++)
            {
                if (!shared[k] && !first[k])
                    continue;

                var reach = shared[k] ? SharedReach * SharedReach : int.MaxValue;
                var squared = Near(shown, kept[k]);
                for (var i = 0; i < size; i++)
                {
                    if (squared[i] >= best[i] || squared[i] > reach)
                        continue;

                    claim[i] = k;
                    best[i] = squared[i];
                }
            }

            // The pixels each part claims, one part after another.
            var starts = new int[kept.Count + 1];
            foreach (var k in claim)
            {
                if (k >= 0)
                    starts[k + 1]++;
            }

            for (var k = 0; k < kept.Count; k++)
            {
                starts[k + 1] += starts[k];
            }

            var claimed = new int[starts[^1]];
            var filled = (int[]) starts.Clone();
            for (var i = 0; i < size; i++)
            {
                if (claim[i] >= 0)
                    claimed[filled[claim[i]]++] = i;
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

                    var isShort = !BelowWrapped(kept[k], s);
                    var dark = rig.Parts[kept[k]].Cloth.Dark[BodyRigClothSides.Index(s, facing)];
                    if (rig.Parts[kept[k]].Cloth.Of(s, facing).From is var from && (from != facing || dark))
                    {
                        WriteSide(k, cloth, from, s, isShort, dark);
                        continue;
                    }

                    Write(k, cloth, baked.Maps[s]);
                    if (baked.ShortMaps[s] is { } map && isShort)
                        Write(k, cloth, map);
                }
                else if (worn == BodyRigWear.Wrap && BodyRigRules.Covers(s, worn))
                {
                    BodyRigFabric.Shade(rig, kept, k, shown, facing, baked.Tones[s]!);
                }
            }

            // What a part wears of a human part: for each pixel it claims, the garment pixel times two, or None. It is one more
            // where that is cloth that shows there on a human, rather than the nearest to it that does.
            int[] Sample(int k, BodyRigWear wear, bool loose)
            {
                var cloth = new int[starts[k + 1] - starts[k]];
                Array.Fill(cloth, None);
                if (cloth.Length == 0 || FitTo(kept[k], wear, s) is not { } fitted)
                    return cloth;

                var p = (int) wear - 1;
                var (from, turn) = rig.Parts[kept[k]].Cloth.Of(s, facing);
                var humanNear = human.Near[from][p];
                var cell = human.Cell[from];
                for (var n = 0; n < cloth.Length; n++)
                {
                    var i = claimed[starts[k] + n];
                    var sx = fitted.X[i] - rig.FrameX;
                    var sy = fitted.Y[i] - rig.FrameY;
                    if (sx is < 0 or >= Frame || sy is < 0 or >= Frame)
                        continue;

                    var at = Unturned(sx, sy, turn);
                    if (!loose)
                    {
                        if (humanNear.Squared[at] <= ExtraReach * ExtraReach && cell[at] == p)
                            cloth[n] = at * 2 + 1;
                    }
                    else if (cell[at] == p)
                    {
                        cloth[n] = at * 2 + 1;
                    }
                    else if (human.Full[from][p][at] && humanNear.Squared[at] <= InpaintReach * InpaintReach)
                    {
                        // The cloth this pixel should wear is hidden behind another human part (a sleeve over the
                        // chest in a side view): take the nearest cloth of this part that does show.
                        cloth[n] = humanNear.Nearest[at] * 2;
                    }
                }

                return cloth;
            }

            // How much of a part's own pixels found the cloth they should wear.
            double Found(int k, int[] cloth)
            {
                int own = 0, found = 0;
                for (var n = 0; n < cloth.Length; n++)
                {
                    if (shown[claimed[starts[k] + n]] != kept[k])
                        continue;

                    own++;
                    if (cloth[n] % 2 == 1)
                        found++;
                }

                return own == 0 ? 1 : (double) found / own;
            }

            void WriteSide(int k, int[] cloth, int from, int slot, bool isShort, bool dark)
            {
                var sides = baked.Sides[slot] ??= new ushort[BodyRigRules.SheetBytes(canvas) / 4];
                for (var n = 0; n < cloth.Length; n++)
                {
                    var i = claimed[starts[k] + n];
                    if (cloth[n] != None)
                        sides[BodyRigRules.PixelIndex(canvas, facing, i % canvas, i / canvas) / 4] = BodyRigFabric.Side(from, cloth[n] / 2, isShort, dark);
                }
            }

            void Write(int k, int[] cloth, byte[] map)
            {
                for (var n = 0; n < cloth.Length; n++)
                {
                    if (cloth[n] == None)
                        continue;

                    var at = cloth[n] / 2;
                    var x = claimed[starts[k] + n] % canvas;
                    var y = claimed[starts[k] + n] / canvas;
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

    /// <summary>The pixel of a human frame that lies at a place of it once it is turned clockwise by so many quarters.</summary>
    private static int Unturned(int x, int y, int quarters)
    {
        const int last = Frame - 1;
        return quarters switch
        {
            1 => (last - x) * Frame + y,
            2 => (last - y) * Frame + last - x,
            3 => x * Frame + last - y,
            _ => y * Frame + x,
        };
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

    internal readonly record struct RowSpans(int Top, int Bottom, int[] First, int[] Last);

    /// <summary>Each row's first and last column, with empty rows inside the silhouette taking the nearest row's.</summary>
    internal static RowSpans? Rows(bool[] mask, int size)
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
    internal static int Spread(int position, int start, int end, int sourceStart, int sourceEnd)
    {
        if (end == start)
            return (int) Math.Floor((sourceStart + sourceEnd) / 2.0);

        return sourceStart + (int) Math.Floor((double) ((position - start) * (sourceEnd - sourceStart)) / (end - start) + 0.5);
    }
}
