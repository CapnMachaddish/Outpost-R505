// Ported from The Powder Toy (GPL-3.0), src/common/RasterGeometry.h. See LICENSE.txt.

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>Works out which pixels a line passes through.</summary>
public static class PowderLines
{
    /// <summary>Every pixel on the line between two points, both included.</summary>
    public static IEnumerable<Vec2i> Between(Vec2i a, Vec2i b)
    {
        var wide = Math.Abs(a.X - b.X) >= Math.Abs(a.Y - b.Y);
        var forwards = wide ? a.X < b.X : a.Y < b.Y;
        var source = forwards ? a : b;
        var delta = forwards ? b - a : a - b;
        var length = wide ? delta.X : delta.Y;
        var rise = wide ? delta.Y : delta.X;
        var step = rise >= 0 ? 1 : -1;
        var offset = 0;
        var error = 0;
        for (var i = 0; i <= length; i++)
        {
            yield return source + (wide ? new Vec2i(i, offset) : new Vec2i(offset, i));

            error += 2 * rise * step;
            if (error < length)
                continue;

            offset += step;
            error -= 2 * length;
        }
    }
}
