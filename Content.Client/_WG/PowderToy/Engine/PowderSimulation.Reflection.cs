// Ported from The Powder Toy (GPL-3.0), src/simulation/Simulation.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>Finds which way a surface faces, so that photons and neutrons bounce off it.</summary>
public sealed partial class PowderSimulation
{
    private static readonly int[] EdgeX = { 1, 1, 0, -1, -1, -1, 0, 1 };
    private static readonly int[] EdgeY = { 0, 1, 1, 1, 0, -1, -1, -1 };
    private static readonly int[] EdgeNext = { 0x83, 0x07, 0x0E, 0x1C, 0x38, 0x70, 0xE0, 0xC1 };

    /// <summary>The surface's normal near a point, looking ahead along a direction. False if it has none.</summary>
    private bool TryGetNormal(uint type, float x0, float y0, float dx, float dy, out float normalX, out float normalY)
    {
        normalX = 0;
        normalY = 0;
        dx /= NormalFrac;
        dy /= NormalFrac;

        for (var i = 0; i < NormalInterp; i++)
        {
            var x = (int) (x0 + 0.5f);
            var y = (int) (y0 + 0.5f);
            if (!InBounds(x, y))
                return false;

            if (IsBoundary(type, x, y))
            {
                if (type == Pt.PHOT)
                    PhotoelectricEffect(x, y);

                return TryGetNormal(type, x, y, dx, dy, out normalX, out normalY);
            }

            x0 += dx;
            y0 += dy;
        }

        return false;
    }

    private bool TryGetNormal(uint type, int x, int y, float dx, float dy, out float normalX, out float normalY)
    {
        normalX = 0;
        normalY = 0;
        if (dx == 0 && dy == 0 || !IsBoundary(type, x, y))
            return false;

        var refracts = (type & Refract) != 0;
        var leftMask = refracts ? 0xFF : DirectionMask(-dy, dx);
        var rightMask = refracts ? 0xFF : DirectionMask(dy, -dx);
        int leftX = x, leftY = y, leftEdge = -1;
        int rightX = x, rightY = y, rightEdge = -1;
        bool left = true, right = true;
        var steps = 0;
        for (var i = 0; i < SurfRange; i++)
        {
            if (left)
                left = NextBoundary(type, ref leftX, ref leftY, leftMask, ref leftEdge, true);
            if (right)
                right = NextBoundary(type, ref rightX, ref rightY, rightMask, ref rightEdge, false);

            steps += (left ? 1 : 0) + (right ? 1 : 0);
            if (!left && !right)
                break;
        }

        if (steps < NormalMinEst || leftX == rightX && leftY == rightY)
            return false;

        var ex = (float) (rightX - leftX);
        var ey = (float) (rightY - leftY);
        var scale = (float) (1.0f / HypotDouble(ex, ey));
        normalX = ey * scale;
        normalY = -ex * scale;
        return true;
    }

    /// <summary>Lights semiconductor junctions that light falls on.</summary>
    private void PhotoelectricEffect(int nx, int ny)
    {
        var at = ny * XRes + nx;
        var r = Map[at];
        if (Typ(r) != Pt.PSCN || Parts[Id(r)].Life != 0)
            return;

        if (Typ(Map[at - 1]) != Pt.NSCN && Typ(Map[at + 1]) != Pt.NSCN &&
            Typ(Map[at - XRes]) != Pt.NSCN && Typ(Map[at + XRes]) != Pt.NSCN)
        {
            return;
        }

        Parts[Id(r)].Ctype = Pt.PSCN;
        PartChangeType(Id(r), nx, ny, Pt.SPRK);
        Parts[Id(r)].Life = 4;
    }

    private static int DirectionMask(float dx, float dy)
    {
        return (dx >= 0 ? 1 : 0) |
               (dx + dy >= 0 ? 2 : 0) |
               (dy >= 0 ? 4 : 0) |
               (dy - dx >= 0 ? 8 : 0) |
               (dx <= 0 ? 16 : 0) |
               (dx + dy <= 0 ? 32 : 0) |
               (dy <= 0 ? 64 : 0) |
               (dy - dx <= 0 ? 128 : 0);
    }

    private bool IsBlocking(uint type, int x, int y)
    {
        if ((type & Refract) == 0)
            return EvalMove((int) type, x, y) == 0;

        return InBounds(x, y) && Typ(Map[y * XRes + x]) is Pt.GLAS or Pt.BGLA;
    }

    private bool IsBoundary(uint type, int x, int y)
    {
        return IsBlocking(type, x, y) &&
               !(IsBlocking(type, x, y - 1) && IsBlocking(type, x, y + 1) &&
                 IsBlocking(type, x - 1, y) && IsBlocking(type, x + 1, y));
    }

    private bool NextBoundary(uint type, ref int x, ref int y, int directions, ref int edge, bool reverse)
    {
        if (x <= 0 || x >= XRes - 1 || y <= 0 || y >= YRes - 1)
            return false;

        if (edge != -1)
            directions &= EdgeNext[edge];

        var mask = 0;
        for (var i = 0; i < 8; i++)
        {
            if ((directions & 1 << i) != 0 && IsBlocking(type, x + EdgeX[i], y + EdgeY[i]))
                mask |= 1 << i;
        }

        for (var i = 0; i < 8; i++)
        {
            var n = i + (reverse ? 1 : -1) & 7;
            if ((mask & 1 << i) == 0 || (mask & 1 << n) != 0)
                continue;

            x += EdgeX[i];
            y += EdgeY[i];
            edge = i;
            return true;
        }

        return false;
    }
}
