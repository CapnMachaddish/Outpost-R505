namespace Content.Shared._WG.BodyRig;

/// <summary>
/// Makes the map that has flames drawn for a human burn on a custom body. Flames are a texture, so nothing is
/// stretched: each column of the body takes a column of the human's flames, beginning at its own top and ending at its
/// own bottom, and what is left in between repeats.
/// </summary>
public static class BodyRigFire
{
    /// <summary>How far flames reach over what burns, and sparks beside it.</summary>
    private const int Lick = 8;

    private const int Sparks = 4;

    /// <summary>A gap in a column that is wider than this has what is below it burn by itself.</summary>
    private const int Gap = 3;

    /// <summary>Columns of a human this much as tall as the tallest have flames to repeat.</summary>
    private const float Tall = 0.7f;

    private const int Frame = BodyRigRules.FrameSize;

    /// <summary>Writes a facing of the map, for the parts that show.</summary>
    public static void Map(BodyRigData rig, BodyRigHuman human, bool[] showing, int facing, byte[] map)
    {
        var canvas = rig.Canvas;
        var scale = canvas / Frame;
        var body = new bool[canvas * canvas];
        for (var i = 0; i < body.Length; i++)
        {
            for (var p = 0; p < rig.Parts.Count && !body[i]; p++)
            {
                body[i] = showing[p] && BodyRigRules.Opaque(rig.Parts[p], canvas, facing, i % canvas, i / canvas);
            }
        }

        var source = new bool[Frame * Frame];
        foreach (var part in human.Full[facing])
        {
            for (var i = 0; i < source.Length; i++)
            {
                source[i] |= part[i];
            }
        }

        if (!Span(body, canvas, out var left, out var right) || !Span(source, Frame, out var humanLeft, out var humanRight))
            return;

        var columns = new (int Top, int Bottom)[Frame];
        var tallest = 0;
        for (var x = humanLeft; x <= humanRight; x++)
        {
            var runs = Runs(source, Frame, x, Frame);
            columns[x] = runs.Count > 0 ? runs[0] : (0, 0);
            tallest = Math.Max(tallest, columns[x].Bottom - columns[x].Top);
        }

        var first = humanLeft;
        while (first < humanRight && columns[first].Bottom - columns[first].Top < tallest * Tall)
        {
            first++;
        }

        var last = humanRight;
        while (last > first && columns[last].Bottom - columns[last].Top < tallest * Tall)
        {
            last--;
        }

        var shift = (humanLeft + humanRight) / 2 - (left + right) / 2;
        for (var x = Math.Max(0, left - Sparks); x <= Math.Min(canvas - 1, right + Sparks); x++)
        {
            int from;
            if (x < left)
                from = humanLeft - (left - x);
            else if (x > right)
                from = humanRight + (x - right);
            else if ((from = x + shift) < humanLeft || from > humanRight)
                from = first + MathHelper.Mod(from - first, last - first + 1);

            if (from is < 0 or >= Frame)
                continue;

            var humanX = Math.Clamp(from, humanLeft, humanRight);
            // As many stretches as the human has there burn each as its own, so that a human's flames are as drawn.
            var alike = Runs(source, Frame, humanX, Gap);
            var runs = Runs(body, canvas, Math.Clamp(x, left, right), Gap);
            // Upper ones last, as their flames are in front of the licks of those below.
            for (var r = runs.Count - 1; r >= 0; r--)
            {
                var (top, bottom) = runs[r];
                var column = alike.Count == runs.Count ? alike[r] : columns[humanX];
                for (var y = Math.Max(0, top - Lick); y <= Math.Min(canvas - 1, bottom + 1); y++)
                {
                    var sy = Row(y, top, bottom, column.Top, column.Bottom, x);
                    if (sy is < 0 or >= Frame)
                        continue;

                    var o = BodyRigRules.PixelIndex(canvas, facing, x, y);
                    map[o] = (byte) (128 + from - x / scale);
                    map[o + 1] = (byte) (128 + sy - y / scale);
                    map[o + 3] = 255;
                }
            }
        }
    }

    /// <summary>The row of the human's flames that burns at a row of a run of the body.</summary>
    private static int Row(int y, int top, int bottom, int humanTop, int humanBottom, int x)
    {
        var down = y - top;
        var up = bottom - y;
        var height = humanBottom - humanTop;
        var half = Math.Max(1, height / 2);
        if (down < 0 || up < 0)
            return down < 0 ? humanTop + down : humanBottom - up;

        if (bottom - top <= height)
            return down * 2 < bottom - top ? humanTop + down : humanBottom - up;

        if (down <= half)
            return humanTop + down;

        // What is left of a run taller than a human takes rows from all over, unlike in the next column.
        return up <= half ? humanBottom - up : humanTop + half + ((down - half) * 7 + x * 5) % half;
    }

    /// <summary>The first and last column with anything in them.</summary>
    private static bool Span(bool[] mask, int width, out int left, out int right)
    {
        (left, right) = (width, -1);
        for (var i = 0; i < mask.Length; i++)
        {
            if (!mask[i])
                continue;

            left = Math.Min(left, i % width);
            right = Math.Max(right, i % width);
        }

        return right >= 0;
    }

    /// <summary>The stretches of a column with something in them, from the top, joined over small gaps.</summary>
    private static List<(int Top, int Bottom)> Runs(bool[] mask, int width, int x, int gap)
    {
        var runs = new List<(int Top, int Bottom)>();
        for (var y = 0; y < width; y++)
        {
            if (!mask[y * width + x])
                continue;

            if (runs.Count > 0 && y - runs[^1].Bottom <= gap)
                runs[^1] = (runs[^1].Top, y);
            else
                runs.Add((y, y));
        }

        return runs;
    }
}
