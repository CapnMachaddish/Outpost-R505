// Ported from The Powder Toy (GPL-3.0), src/simulation/Editing.cpp and simtools. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>Brushes that change what is there instead of adding particles.</summary>
public enum PowderTool : byte
{
    Heat,
    Cool,
    Air,
    Vacuum,
    PositiveGravity,
    NegativeGravity,
    Mix,
    Cyclone,
    WarmAir,
    CoolAir,
    Wind,
}

/// <summary>What the player's brush does.</summary>
public sealed partial class PowderSimulation
{
    private int _nextLightning;

    /// <summary>Paints an element with a round brush. Element 0 erases.</summary>
    /// <param name="variant">Which Game of Life rule, for LIFE.</param>
    public void Paint(int x, int y, int radius, int type, int variant = 0)
    {
        switch (type)
        {
            // One bolt at a time, with a length set by the brush.
            case Pt.LIGH:
                if (CurrentTick < _nextLightning)
                    return;

                var length = Math.Min(radius * 2, 55);
                _nextLightning = CurrentTick + Math.Max(length / 4, 1);
                CreatePart(-2, x, y, type, length);
                return;
            case Pt.TESC:
                variant = Math.Min(radius * 8 + 7, 300);
                break;
        }

        for (var dy = -radius; dy <= radius; dy++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                if (dx * dx + dy * dy > radius * radius)
                    continue;

                if (type == Pt.NONE)
                    DeletePart(x + dx, y + dy);
                else
                    CreatePart(-2, x + dx, y + dy, type, variant);
            }
        }
    }

    /// <summary>Paints walls, or erases them with <see cref="PowderWall.None"/>. A fan blows along the direction given.</summary>
    public void PaintWall(int x, int y, int radius, byte wall, float blowX, float blowY)
    {
        var cellX = x / Cell;
        var cellY = y / Cell;
        var reach = wall == PowderWall.Stream ? 0 : radius / Cell;
        for (var cy = cellY - reach; cy <= cellY + reach; cy++)
        {
            for (var cx = cellX - reach; cx <= cellX + reach; cx++)
            {
                if (!InCellBounds(cx, cy) || wall == PowderWall.Stream && HasStreamNear(cx, cy))
                    continue;

                var c = cy * XCells + cx;
                if (wall == PowderWall.Gravity || Walls[c] == PowderWall.Gravity)
                    GravWallChanged = true;

                if (wall == PowderWall.Fan && (blowX != 0 || blowY != 0))
                {
                    FanX[c] = blowX;
                    FanY[c] = blowY;
                }

                Walls[c] = wall;
                WallPower[c] = 0;
            }
        }
    }

    /// <summary>Uses a tool on everything under a round brush.</summary>
    public void UseTool(int x, int y, int radius, PowderTool tool, float dragX, float dragY)
    {
        for (var dy = -radius; dy <= radius; dy++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                if (dx * dx + dy * dy <= radius * radius && InBounds(x + dx, y + dy))
                    UseTool(x + dx, y + dy, tool, x, y, dragX, dragY);
            }
        }
    }

    private void UseTool(int x, int y, PowderTool tool, int centreX, int centreY, float dragX, float dragY)
    {
        var at = y * XRes + x;
        var c = y / Cell * XCells + x / Cell;
        switch (tool)
        {
            case PowderTool.Heat:
            case PowderTool.Cool:
                var r = Photons[at] != 0 ? Photons[at] : Map[at];
                if (r == 0)
                    return;

                ref var part = ref Parts[Id(r)];
                var step = part.Type is Pt.PUMP or Pt.GPMP ? 0.1f : 2.0f;
                part.Temp = Clamp(part.Temp + (tool == PowderTool.Heat ? step : -step), MinTemp, MaxTemp);
                break;
            case PowderTool.Air:
            case PowderTool.Vacuum:
                Air.Pressure[c] = Clamp(Air.Pressure[c] + (tool == PowderTool.Air ? 0.05f : -0.05f), MinPressure, MaxPressure);
                break;
            case PowderTool.PositiveGravity:
                GravityMass[c] = 5.0f;
                break;
            case PowderTool.NegativeGravity:
                GravityMass[c] = -5.0f;
                break;
            case PowderTool.WarmAir:
            case PowderTool.CoolAir:
                if (AmbientHeat)
                    Air.Heat[c] = Clamp(Air.Heat[c] + (tool == PowderTool.WarmAir ? 2.0f : -2.0f), MinTemp, MaxTemp);
                break;
            case PowderTool.Wind:
                Air.Vx[c] += dragX * 0.01f;
                Air.Vy[c] += dragY * 0.01f;
                break;
            case PowderTool.Cyclone:
                // Once for each cell.
                if (x % Cell != 0 || y % Cell != 0 || x == centreX && y == centreY)
                    return;

                var dx = (float) (centreX - x);
                var dy = (float) (centreY - y);
                var scale = 1 / 16.0f / Sqrt(dx * dx + dy * dy);
                Air.Vx[c] = Clamp(Air.Vx[c] + dy * scale, MinPressure, MaxPressure);
                Air.Vy[c] = Clamp(Air.Vy[c] - dx * scale, MinPressure, MaxPressure);
                break;
            case PowderTool.Mix:
                Mix(x, y);
                break;
        }
    }

    /// <summary>Now and then swaps a particle with another of the same state nearby.</summary>
    private void Mix(int x, int y)
    {
        const uint movable = Props.Powder | Props.Liquid | Props.Gas;
        const uint states = movable | Props.Solid | Props.Energy;
        const int distance = 10;

        var one = Map[y * XRes + x];
        if (one == 0 || Random.NextUint() % 100 != 0 || (Elements[Typ(one)].Properties & movable) == 0)
            return;

        var nx = x + (int) (Random.NextUint() % distance) - distance / 2;
        var ny = y + (int) (Random.NextUint() % distance) - distance / 2;
        if (!InBounds(nx, ny))
            return;

        var other = Map[ny * XRes + nx];
        if (other == 0 || (Elements[Typ(one)].Properties & states) != (Elements[Typ(other)].Properties & states))
            return;

        Map[y * XRes + x] = other;
        Parts[Id(other)].X = x;
        Parts[Id(other)].Y = y;
        Map[ny * XRes + nx] = one;
        Parts[Id(one)].X = nx;
        Parts[Id(one)].Y = ny;
    }

    private bool HasStreamNear(int cx, int cy)
    {
        for (var y = cy - 1; y <= cy + 1; y++)
        {
            for (var x = cx - 1; x <= cx + 1; x++)
            {
                if (InCellBounds(x, y) && Walls[y * XCells + x] == PowderWall.Stream)
                    return true;
            }
        }

        return false;
    }
}
