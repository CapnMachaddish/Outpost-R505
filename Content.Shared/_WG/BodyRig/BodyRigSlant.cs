using System.Linq;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// The art of items turned by half a quarter, as pixels of their own. Drawn turned, each pixel would be a square on its
/// corner, and a line that runs diagonally, whose pixels only touch at theirs, would come apart into a row of those.
/// </summary>
public static class BodyRigSlant
{
    /// <summary>How far the art is turned, in degrees clockwise. The quarters left are turned as a layer is.</summary>
    public const int Turn = 45;

    /// <summary>The alpha over which a pixel is the item's.</summary>
    private const byte Solid = 64;

    /// <summary>How far half a pixel goes along both ways once it is turned.</summary>
    private static readonly double Half = Math.Sqrt(0.5);

    /// <summary>Whether something turned by some degrees is half a quarter off the square.</summary>
    public static bool Is(int degrees)
    {
        return degrees % (Turn * 2) != 0 && degrees % Turn == 0;
    }

    /// <summary>The size of the square that holds art once it is turned about its middle.</summary>
    /// <param name="arts">Straight-alpha RGBA, row by row.</param>
    public static int SizeOf(IEnumerable<byte[]> arts, int size)
    {
        var most = 1.0;
        foreach (var art in arts)
        {
            for (var i = 0; i < size * size; i++)
            {
                if (art[i * 4 + 3] == 0)
                    continue;

                var (x, y) = (Math.Abs(i % size + 0.5 - size / 2.0), Math.Abs(i / size + 0.5 - size / 2.0));
                most = Math.Max(most, (x + y) * Half + 1);
            }
        }

        return (int) Math.Ceiling(most) * 2;
    }

    /// <summary>For each pixel of the turned art, the pixel of the art that is there, or -1.</summary>
    /// <param name="turned">The size of the turned art (<see cref="SizeOf"/>).</param>
    public static int[] Map(byte[] art, int size, int turned)
    {
        bool Has(int x, int y) => x >= 0 && y >= 0 && x < size && y < size && art[(y * size + x) * 4 + 3] > Solid;

        // Where a place in the art, in halves of a pixel from its corner, is once turned.
        int At(int x, int y)
        {
            var (right, down) = ((x - size) / 2.0, (y - size) / 2.0);
            var (column, row) = ((int) Math.Floor((right - down) * Half + turned / 2.0), (int) Math.Floor((right + down) * Half + turned / 2.0));
            return column >= 0 && row >= 0 && column < turned && row < turned ? row * turned + column : -1;
        }

        var map = new int[turned * turned];
        for (var i = 0; i < map.Length; i++)
        {
            var (right, down) = (i % turned + 0.5 - turned / 2.0, i / turned + 0.5 - turned / 2.0);
            var (x, y) = ((int) Math.Floor((right + down) * Half + size / 2.0), (int) Math.Floor((down - right) * Half + size / 2.0));
            // What touches nothing but corners goes by its middle below, or it would leave specks beside the line.
            var shows = x >= 0 && y >= 0 && x < size && y < size && art[(y * size + x) * 4 + 3] > 0 && !IsLoose(x, y);
            map[i] = shows ? y * size + x : -1;
        }

        for (var i = 0; i < size * size; i++)
        {
            var (x, y) = (i % size, i / size);
            if (!Has(x, y))
                continue;

            if (IsLoose(x, y))
                Put(x * 2 + 1, y * 2 + 1, i);

            // Where two only touch at a corner, that is filled.
            if (Has(x + 1, y + 1) && !Has(x + 1, y) && !Has(x, y + 1))
                Put(x * 2 + 2, y * 2 + 2, i);

            if (Has(x - 1, y + 1) && !Has(x - 1, y) && !Has(x, y + 1))
                Put(x * 2, y * 2 + 2, i);
        }

        return map;

        bool IsLoose(int x, int y) => Has(x, y) && !Has(x - 1, y) && !Has(x + 1, y) && !Has(x, y - 1) && !Has(x, y + 1);

        void Put(int x, int y, int from)
        {
            if (At(x, y) is >= 0 and var to && map[to] < 0)
                map[to] = from;
        }
    }

    /// <summary>The turned art, by its map.</summary>
    public static byte[] Paint(byte[] art, int[] map)
    {
        var turned = new byte[map.Length * 4];
        for (var i = 0; i < map.Length; i++)
        {
            if (map[i] >= 0)
                Array.Copy(art, map[i] * 4, turned, i * 4, 4);
        }

        return turned;
    }
}
