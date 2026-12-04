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
