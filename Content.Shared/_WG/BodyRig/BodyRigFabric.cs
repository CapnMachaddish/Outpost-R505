namespace Content.Shared._WG.BodyRig;

/// <summary>
/// The cloth of wrapped parts. Their shape is nothing like a leg's, so a garment's legs aren't stretched over them: the
/// part is shaded by its outline in a few tones, and what the tones are is taken from the garment
/// (<see cref="BodyRigSwatch"/>). See Docs/_WG/BodyRig/DESIGN.md, "As built".
/// </summary>
public static class BodyRigFabric
{
    /// <summary>Tones of the cloth, darkest first. The trim has as many, which come after them.</summary>
    public const int Tones = 5;

    /// <summary>How lit a pixel is from which it takes each tone but the darkest.</summary>
    private static readonly double[] Lit = { 0.4, 0.6, 0.86, 0.95 };

    /// <summary>The least a part measures both ways to show the garment's trim.</summary>
    private const int TrimmedSide = 10;

    /// <summary>How thick the trim is, and how far down a part it runs.</summary>
    private const int TrimWidth = 2;

    private const double TrimHeight = 0.46;

    /// <summary>East and west, after south and north.</summary>
    private const int FirstSide = 2;

    /// <summary>Whether a human's legs show at a pixel of the frame, on which garments have the cloth to wrap with.</summary>
    public static bool IsLeg(BodyRigHuman human, int facing, int at)
    {
        return human.Shown[facing][at] is (int) BodyRigWear.RLeg - 1 or (int) BodyRigWear.LLeg - 1;
    }

    /// <summary>Shades a wrapped part in one facing: for each pixel of a sheet, its tone plus one.</summary>
    /// <param name="order">The parts a slot sees, lowest first.</param>
    /// <param name="index">Which of those it is.</param>
    /// <param name="shown">Per canvas pixel, the part that shows there.</param>
    public static void Shade(BodyRigData rig, IReadOnlyList<int> order, int index, int[] shown, int facing, byte[] tones)
    {
        var canvas = rig.Canvas;
        var part = order[index];
        var solid = new bool[canvas * canvas];
        int left = canvas, right = -1, top = canvas, bottom = -1;
        for (var i = 0; i < solid.Length; i++)
        {
            solid[i] = BodyRigRules.Opaque(rig.Parts[part], canvas, facing, i % canvas, i / canvas);
            if (!solid[i])
                continue;

            (left, right) = (Math.Min(left, i % canvas), Math.Max(right, i % canvas));
            (top, bottom) = (Math.Min(top, i / canvas), Math.Max(bottom, i / canvas));
        }

        if (right < 0)
            return;

        var width = right - left + 1;
        var height = bottom - top + 1;
        // Along the flank of a part that lies down, as a barrel does in a side view.
        var trimmed = facing >= FirstSide && width > height && height >= TrimmedSide;
        var depth = Depth(solid, canvas);
        var light = Light(solid, depth, canvas);
        var above = new bool[rig.Parts.Count];
        for (var i = index + 1; i < order.Count; i++)
        {
            above[order[i]] = true;
        }

        for (var x = left; x <= right; x++)
        {
            int high = -1, low = -1;
            for (var y = top; y <= bottom; y++)
            {
                if (!solid[y * canvas + x])
                    continue;

                low = y;
                if (high < 0)
                    high = y;
            }

            var trim = high + (int) ((low - high) * TrimHeight);
            for (var y = top; y <= bottom; y++)
            {
                var i = y * canvas + x;
                if (shown[i] != part)
                    continue;

                var lit = Level(light[i]);
                var shade = lit >= 3 ? 1 : 0;
                var onTrim = trimmed && y >= trim && y < trim + TrimWidth && depth[i] > 2;
                int tone;
                if (depth[i] <= 1)
                    tone = shade;
                else if (IsUnder(x, y))
                    tone = onTrim ? Tones : shade;
                else
                    tone = onTrim ? Tones + Math.Clamp(lit, 1, 3) : lit;

                tones[BodyRigRules.PixelIndex(canvas, facing, x, y) / 4] = (byte) (tone + 1);
            }
        }

        // Whether another part is drawn over the one beside it, and so puts it in the shade.
        bool IsUnder(int x, int y)
        {
            return Over(x - 1, y) || Over(x + 1, y) || Over(x, y - 1) || Over(x, y + 1);
        }

        bool Over(int x, int y)
        {
            return x >= 0 && y >= 0 && x < canvas && y < canvas && shown[y * canvas + x] is >= 0 and var at && above[at];
        }
    }

    private static int Level(double light)
    {
        var level = 0;
        while (level < Lit.Length && light >= Lit[level])
        {
            level++;
        }

        return level;
    }

    /// <summary>How far each pixel of a silhouette is from what is outside it, the canvas's edge included.</summary>
    private static double[] Depth(bool[] solid, int canvas)
    {
        var size = canvas + 2;
        var outside = new bool[size * size];
        Array.Fill(outside, true);
        for (var i = 0; i < solid.Length; i++)
        {
            outside[(i / canvas + 1) * size + i % canvas + 1] = !solid[i];
        }

        var field = BodyRigDistance.Compute(outside, size, size);
        var depth = new double[solid.Length];
        for (var i = 0; i < depth.Length; i++)
        {
            depth[i] = field.Distance(i % canvas + 1, i / canvas + 1);
        }

        return depth;
    }

    /// <summary>How lit a silhouette is from above and the front when it is blown up like a balloon, from 0 to 1.</summary>
    private static double[] Light(bool[] solid, double[] depth, int canvas)
    {
        var radius = 2.0;
        foreach (var deep in depth)
        {
            radius = Math.Max(radius, deep);
        }

        var height = new double[depth.Length];
        for (var i = 0; i < height.Length; i++)
        {
            if (solid[i])
                height[i] = Math.Sqrt(Math.Max(0, radius * radius - (radius - depth[i]) * (radius - depth[i])));
        }

        // The ridge down its middle is sharp otherwise.
        height = Blur(Blur(height, canvas), canvas);
        var light = new double[height.Length];
        for (var i = 0; i < light.Length; i++)
        {
            var x = i % canvas;
            var y = i / canvas;
            var across = x > 0 && x < canvas - 1 ? (height[i + 1] - height[i - 1]) / 2 : 0;
            var down = y > 0 && y < canvas - 1 ? (height[i + canvas] - height[i - canvas]) / 2 : 0;
            light[i] = Math.Clamp((down * 0.62 + 0.78) / Math.Sqrt(1 + across * across + down * down), 0, 1);
        }

        return light;
    }

    private static double[] Blur(double[] values, int canvas)
    {
        var blurred = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    var x = Math.Clamp(i % canvas + dx, 0, canvas - 1);
                    var y = Math.Clamp(i / canvas + dy, 0, canvas - 1);
                    blurred[i] += values[y * canvas + x] / 9;
                }
            }
        }

        return blurred;
    }

    /// <summary>The bit of <see cref="BodyRigBaked.Sides"/> for cloth that a garment too short to wrap around parts lacks.</summary>
    private const int LongOnly = 1 << 15;

    /// <summary>The bit for cloth in shadow, and how much of its light that keeps.</summary>
    private const int InShadow = 1 << 14;

    private const float ShadowLight = 0.55f;

    private const int FramePixels = BodyRigRules.FrameSize * BodyRigRules.FrameSize;

    /// <summary>What <see cref="BodyRigBaked.Sides"/> has for a pixel: a side of the garment and a pixel of it.</summary>
    /// <param name="isShort">Whether garments too short to wrap around parts reach there too.</param>
    /// <param name="dark">Whether it is in shadow there.</param>
    public static ushort Side(int facing, int pixel, bool isShort, bool dark = false)
    {
        return (ushort) (1 + facing * FramePixels + pixel | (isShort ? 0 : LongOnly) | (dark ? InShadow : 0));
    }

    /// <summary>
    /// Adds to the sides of garments what a map says of the side it is seen from, for a slot that wraps around nothing, so that
    /// they alone say where all of its cloth is.
    /// </summary>
    public static void Fold(byte[] map, ushort[] sides, int canvas)
    {
        const int frame = BodyRigRules.FrameSize;
        var scale = canvas / frame;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < canvas * canvas; i++)
            {
                var o = BodyRigRules.PixelIndex(canvas, f, i % canvas, i / canvas);
                if (map[o + 3] == 0 || sides[o / 4] != 0)
                    continue;

                var x = i % canvas / scale + map[o] - 128;
                var y = i / canvas / scale + map[o + 1] - 128;
                sides[o / 4] = Side(f, y * frame + x, true);
            }
        }
    }

    /// <summary>The map that <see cref="Fold"/> added to the sides of garments.</summary>
    public static byte[] Unfold(ushort[] sides, int canvas)
    {
        const int frame = BodyRigRules.FrameSize;
        var scale = canvas / frame;
        var map = new byte[BodyRigRules.SheetBytes(canvas)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < canvas * canvas; i++)
            {
                var o = BodyRigRules.PixelIndex(canvas, f, i % canvas, i / canvas);
                var at = sides[o / 4] - 1 - f * FramePixels;
                // Of its own side, only what is in shadow was there before.
                if (at is < 0 or >= FramePixels)
                    continue;

                map[o] = (byte) (128 + at % frame - i % canvas / scale);
                map[o + 1] = (byte) (128 + at / frame - i / canvas / scale);
                map[o + 3] = 255;
            }
        }

        return map;
    }

    /// <summary>
    /// A garment as a body wears it, for one that takes cloth from several sides of it, which no map can do: a sheet of
    /// the body's canvas.
    /// </summary>
    /// <param name="map">The map for the cloth that comes from the side it is seen from; null where the sides have that too.</param>
    /// <param name="sides">Where on which side the rest comes from.</param>
    /// <param name="art">The garment's 32x32 art in a facing.</param>
    /// <param name="isShort">Whether it is too short to wrap around parts.</param>
    public static byte[] Paint(byte[]? map, ushort[] sides, Func<int, byte[]> art, bool isShort, int canvas)
    {
        const int frame = BodyRigRules.FrameSize;
        var sheet = new byte[BodyRigRules.SheetBytes(canvas)];
        var scale = canvas / frame;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < canvas * canvas; i++)
            {
                var o = BodyRigRules.PixelIndex(canvas, f, i % canvas, i / canvas);
                int side = sides[o / 4];
                if (side != 0 && (!isShort || (side & LongOnly) == 0))
                {
                    var at = (side & ~(LongOnly | InShadow)) - 1;
                    Array.Copy(art(at / FramePixels), at % FramePixels * 4, sheet, o, 4);
                    for (var c = 0; c < 3 && (side & InShadow) != 0; c++)
                    {
                        sheet[o + c] = (byte) (sheet[o + c] * ShadowLight);
                    }

                    continue;
                }

                if (map == null || map[o + 3] == 0)
                    continue;

                var x = i % canvas / scale + map[o] - 128;
                var y = i / canvas / scale + map[o + 1] - 128;
                if (x is >= 0 and < frame && y is >= 0 and < frame)
                    Array.Copy(art(f), (y * frame + x) * 4, sheet, o, 4);
            }
        }

        return sheet;
    }

    /// <summary>A clothing map whose wrapped parts wear a garment's cloth.</summary>
    /// <param name="map">The map, on which those parts are bare.</param>
    /// <param name="tones">What <see cref="Shade"/> gave them.</param>
    public static byte[] Lay(byte[] map, byte[] tones, BodyRigSwatch swatch, int canvas)
    {
        const int frame = BodyRigRules.FrameSize;
        var laid = (byte[]) map.Clone();
        var scale = canvas / frame;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < canvas * canvas; i++)
            {
                var x = i % canvas;
                var y = i / canvas;
                var o = BodyRigRules.PixelIndex(canvas, f, x, y);
                if (tones[o / 4] == 0 || swatch.Texel(f, tones[o / 4] - 1) is not (>= 0 and var texel))
                    continue;

                laid[o] = (byte) (128 + texel % frame - x / scale);
                laid[o + 1] = (byte) (128 + texel / frame - y / scale);
                laid[o + 3] = 255;
            }
        }

        return laid;
    }
}
