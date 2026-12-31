namespace Content.Shared._WG.BodyRig;

/// <summary>
/// Exact Euclidean distance transform with the nearest pixel, in two passes (Meijster et al.): for every pixel of
/// a grid, how far the nearest set pixel of a mask is and which it is.
/// </summary>
public static class BodyRigDistance
{
    /// <summary>Distance and nearest set pixel of every pixel; <see cref="Nearest"/> is -1 everywhere for an empty mask.</summary>
    public sealed class Field(int width, int[] squared, int[] nearest)
    {
        /// <summary>Squared distance, or <see cref="int.MaxValue"/> with nothing set.</summary>
        public readonly int[] Squared = squared;

        /// <summary>Index (y * width + x) of the nearest set pixel.</summary>
        public readonly int[] Nearest = nearest;

        public double Distance(int x, int y)
        {
            var squared = Squared[y * width + x];
            return squared == int.MaxValue ? double.PositiveInfinity : Math.Sqrt(squared);
        }
    }

    public static Field Compute(bool[] mask, int width, int height)
    {
        var squared = new int[width * height];
        var nearest = new int[width * height];
        if (Array.IndexOf(mask, true) < 0)
        {
            Array.Fill(squared, int.MaxValue);
            Array.Fill(nearest, -1);
            return new Field(width, squared, nearest);
        }

        // Pass 1: per column, the nearest set row above or below, and how far.
        var infinity = width + height;
        var g = new int[width * height];
        var row = new int[width * height];
        for (var x = 0; x < width; x++)
        {
            var last = -1;
            for (var y = 0; y < height; y++)
            {
                if (mask[y * width + x])
                    last = y;

                g[y * width + x] = last < 0 ? infinity : y - last;
                row[y * width + x] = last;
            }

            last = -1;
            for (var y = height - 1; y >= 0; y--)
            {
                if (mask[y * width + x])
                    last = y;

                if (last >= 0 && last - y < g[y * width + x])
                {
                    g[y * width + x] = last - y;
                    row[y * width + x] = last;
                }
            }
        }

        // Pass 2: per row, the lower envelope of the parabolas the columns give. Those with nothing set never reach it.
        var columns = new List<int>();
        for (var x = 0; x < width; x++)
        {
            if (g[x] < infinity)
                columns.Add(x);
        }

        var sites = new int[width];
        var starts = new int[width];
        for (var y = 0; y < height; y++)
        {
            var count = 0;
            sites[0] = columns[0];
            starts[0] = 0;
            for (var c = 1; c < columns.Count; c++)
            {
                var u = columns[c];
                while (count >= 0 && F(starts[count], sites[count], g, y, width) > F(starts[count], u, g, y, width))
                {
                    count--;
                }

                if (count < 0)
                {
                    count = 0;
                    sites[0] = u;
                    starts[0] = 0;
                }
                else
                {
                    var w = 1 + Sep(sites[count], u, g, y, width);
                    if (w < width)
                    {
                        count++;
                        sites[count] = u;
                        starts[count] = w;
                    }
                }
            }

            for (var u = width - 1; u >= 0; u--)
            {
                var site = sites[count];
                var gy = g[y * width + site];
                var i = y * width + u;
                squared[i] = (u - site) * (u - site) + gy * gy;
                nearest[i] = row[y * width + site] * width + site;

                if (u == starts[count] && count > 0)
                    count--;
            }
        }

        return new Field(width, squared, nearest);
    }

    // Whole numbers of 32 bits hold these for grids far larger than any body, and divide several times faster.
    private static int F(int x, int i, int[] g, int y, int width)
    {
        var gi = g[y * width + i];
        return (x - i) * (x - i) + gi * gi;
    }

    private static int Sep(int i, int u, int[] g, int y, int width)
    {
        var gu = g[y * width + u];
        var gi = g[y * width + i];
        var numerator = u * u - i * i + gu * gu - gi * gi;
        var denominator = 2 * (u - i);
        var quotient = numerator / denominator;
        if (numerator % denominator != 0 && numerator < 0)
            quotient--;

        return quotient;
    }
}
