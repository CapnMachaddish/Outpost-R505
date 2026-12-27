// Ported from The Powder Toy (GPL-3.0), src/simulation/Air.cpp. See LICENSE.txt.

using System.Runtime.CompilerServices;
using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>Air pressure, velocity and temperature, one value per cell.</summary>
public sealed class PowderAir
{
    private const float StepPressure = 0.3f;
    private const float StepVelocity = 0.4f;
    private const float Advection = 0.3f;
    private const float VelocityLoss = 0.999f;
    private const float PressureLoss = 0.9999f;
    private const float AdvectionDistance = 0.7f;
    private const float VorticityCoefficient = 0.1f;
    private const float AmbientTemp = RoomTemp + 273.15f;

    private readonly PowderSimulation _sim;

    public float[] Vx = new float[CellCount];
    public float[] Vy = new float[CellCount];
    public float[] Pressure = new float[CellCount];
    public float[] Heat = new float[CellCount];

    public readonly bool[] BlockAir = new bool[CellCount];

    /// <summary>Bit 8 blocks heat outright; insulating particles in the cell count up towards it.</summary>
    public readonly byte[] BlockHeat = new byte[CellCount];

    private float[] _nextVx = new float[CellCount];
    private float[] _nextVy = new float[CellCount];
    private float[] _nextPressure = new float[CellCount];
    private float[] _nextHeat = new float[CellCount];
    private readonly float[] _kernel = new float[9];

    // Cells at the edge or beside something that blocks air (or heat), whose neighbours have to be looked at one by one.
    private readonly bool[] _rough = new bool[CellCount];
    private readonly int[] _blocked = new int[CellCount];
    private readonly float[] _spin = new float[CellCount];

    public PowderAir(PowderSimulation sim)
    {
        _sim = sim;
        var sum = 0.0f;
        for (var j = -1; j < 2; j++)
        {
            for (var i = -1; i < 2; i++)
            {
                // Rounded from double, so every platform's maths library gives the same kernel.
                var weight = (float) Math.Exp(-2.0 * (i * i + j * j));
                _kernel[i + 1 + 3 * (j + 1)] = weight;
                sum += weight;
            }
        }

        sum = 1.0f / sum;
        for (var i = 0; i < _kernel.Length; i++)
        {
            _kernel[i] *= sum;
        }

        Clear();
    }

    public void Clear()
    {
        Array.Clear(Vx);
        Array.Clear(Vy);
        Array.Clear(Pressure);
        Array.Fill(Heat, AmbientTemp);
        Array.Clear(BlockAir);
        Array.Clear(BlockHeat);
    }

    public void CopyFrom(PowderAir from)
    {
        Array.Copy(from.Vx, Vx, CellCount);
        Array.Copy(from.Vy, Vy, CellCount);
        Array.Copy(from.Pressure, Pressure, CellCount);
        Array.Copy(from.Heat, Heat, CellCount);
    }

    public void UpdateHeat()
    {
        var vx = Vx;
        var vy = Vy;
        var hv = Heat;
        var next = _nextHeat;
        var block = BlockHeat;
        var kernel = _kernel;

        for (var i = 0; i < YCells; i++)
        {
            var row = i * XCells;
            hv[row] = hv[row + 1] = hv[row + XCells - 2] = hv[row + XCells - 1] = AmbientTemp;
        }

        for (var i = 0; i < XCells; i++)
        {
            hv[i] = hv[XCells + i] = AmbientTemp;
            hv[(YCells - 2) * XCells + i] = hv[(YCells - 1) * XCells + i] = AmbientTemp;
        }

        var rough = _rough;
        FindBlocked(null, block);
        for (var y = 0; y < YCells; y++)
        {
            for (var x = 0; x < XCells; x++)
            {
                var c = y * XCells + x;
                var dh = 0.0f;
                var dx = 0.0f;
                var dy = 0.0f;
                if (!rough[c])
                {
                    dh = Smooth(hv, kernel, c);
                    dx = Smooth(vx, kernel, c);
                    dy = Smooth(vy, kernel, c);
                }
                else
                {
                    for (var j = -1; j <= 1; j++)
                    {
                        for (var i = -1; i <= 1; i++)
                        {
                            var f = kernel[i + 1 + (j + 1) * 3];
                            var n = c;
                            if (y + j > 0 && y + j < YCells - 1 && x + i > 0 && x + i < XCells - 1 &&
                                (block[c + j * XCells + i] & 0x8) == 0)
                            {
                                n = c + j * XCells + i;
                            }

                            dh += hv[n] * f;
                            dx += vx[n] * f;
                            dy += vy[n] * f;
                        }
                    }
                }

                var tx = x - dx * AdvectionDistance;
                var ty = y - dy * AdvectionDistance;
                if ((MathF.Abs(dx * AdvectionDistance) > 1.0f || MathF.Abs(dy * AdvectionDistance) > 1.0f) &&
                    tx >= 2 && tx < XCells - 2 && ty >= 2 && ty < YCells - 2)
                {
                    TraceSource(x, y, dx, dy, true, ref tx, ref ty);
                }

                var si = (int) tx;
                var sj = (int) ty;
                tx -= si;
                ty -= sj;
                var blocked = (block[c] & 0x8) != 0;
                if (!blocked && si >= 0 && si < XCells - 1 && sj >= 0 && sj < YCells - 1 && tx >= 0.0f && ty >= 0.0f)
                {
                    var s = sj * XCells + si;
                    var odh = dh;
                    dh *= 1.0f - Advection;
                    dh += Advection * (1.0f - tx) * (1.0f - ty) * ((block[s] & 0x8) != 0 ? odh : hv[s]);
                    dh += Advection * tx * (1.0f - ty) * ((block[s + 1] & 0x8) != 0 ? odh : hv[s + 1]);
                    dh += Advection * (1.0f - tx) * ty * ((block[s + XCells] & 0x8) != 0 ? odh : hv[s + XCells]);
                    dh += Advection * tx * ty * ((block[s + XCells + 1] & 0x8) != 0 ? odh : hv[s + XCells + 1]);
                }

                if (blocked)
                    dh = hv[c];

                if (dh > MaxTemp)
                    dh = MaxTemp;
                if (dh < MinTemp)
                    dh = MinTemp;

                next[c] = dh;

                var dvx = vx[c];
                var dvy = vy[c];

                // Warm air rises: the Boussinesq approximation.
                if (x >= 2 && x < XCells - 2 && y >= 2 && y < YCells - 2)
                {
                    _sim.GetGravityField(x * Cell, y * Cell, -1.0f, -1.0f, out var gravityX, out var gravityY);
                    var gravity = MathF.Sqrt(gravityX * gravityX + gravityY * gravityY);
                    if (gravity > 10.0f)
                    {
                        gravityX /= 0.1f * gravity;
                        gravityY /= 0.1f * gravity;
                    }

                    var weight = (hv[c] - AmbientTemp) / 10000.0f;
                    if (weight > 0.01f)
                        weight = 0.01f;

                    dvx += weight * gravityX;
                    dvy += weight * gravityY;
                }

                vx[c] = ClampPressure(dvx);
                vy[c] = ClampPressure(dvy);
            }
        }

        (Heat, _nextHeat) = (_nextHeat, Heat);
    }

    public void Update()
    {
        var vx = Vx;
        var vy = Vy;
        var pv = Pressure;
        var block = BlockAir;
        var kernel = _kernel;

        for (var i = 0; i < YCells; i++)
        {
            var row = i * XCells;
            DampEdge(row);
            DampEdge(row + 1);
            DampEdge(row + XCells - 2);
            DampEdge(row + XCells - 1);
        }

        for (var i = 0; i < XCells; i++)
        {
            DampEdge(i);
            DampEdge(XCells + i);
            DampEdge((YCells - 2) * XCells + i);
            DampEdge((YCells - 1) * XCells + i);
        }

        Still = IsStill();
        if (Still)
            return;

        var rough = _rough;
        var spin = _spin;
        var blocks = FindBlocked(block, null);
        for (var k = 0; k < blocks; k++)
        {
            var c = _blocked[k];
            var x = c % XCells;
            if (c < XCells || c >= CellCount - XCells || x == 0 || x == XCells - 1)
                continue;

            vx[c] = 0.0f;
            vx[c - 1] = 0.0f;
            vx[c + 1] = 0.0f;
            vy[c] = 0.0f;
            vy[c - XCells] = 0.0f;
            vy[c + XCells] = 0.0f;
        }

        for (var y = 1; y < YCells - 1; y++)
        {
            for (var x = 1; x < XCells - 1; x++)
            {
                var c = y * XCells + x;
                var dp = 0.0f;
                dp += vx[c - 1] - vx[c + 1];
                dp += vy[c - XCells] - vy[c + XCells];
                pv[c] = pv[c] * PressureLoss + dp * StepPressure * 0.5f;
            }
        }

        for (var y = 1; y < YCells - 1; y++)
        {
            for (var x = 1; x < XCells - 1; x++)
            {
                var c = y * XCells + x;
                var dx = pv[c - 1] - pv[c + 1];
                var dy = pv[c - XCells] - pv[c + XCells];
                vx[c] = vx[c] * VelocityLoss + dx * StepVelocity * 0.5f;
                vy[c] = vy[c] * VelocityLoss + dy * StepVelocity * 0.5f;
                if (!rough[c])
                    continue;

                if (block[c - 1] || block[c] || block[c + 1])
                    vx[c] = 0;
                if (block[c - XCells] || block[c] || block[c + XCells])
                    vy[c] = 0;
            }
        }

        for (var y = 2; y < YCells - 2; y++)
        {
            for (var x = 2; x < XCells - 2; x++)
            {
                var c = y * XCells + x;
                spin[c] = rough[c]
                    ? Vorticity(y, x)
                    : (vy[c + 1] - vy[c - 1] - (vx[c + XCells] - vx[c - XCells])) * 0.5f;
            }
        }

        for (var y = 0; y < YCells; y++)
        {
            for (var x = 0; x < XCells; x++)
            {
                var c = y * XCells + x;
                var dx = 0.0f;
                var dy = 0.0f;
                var dp = 0.0f;
                if (!rough[c])
                {
                    dx = Smooth(vx, kernel, c);
                    dy = Smooth(vy, kernel, c);
                    dp = Smooth(pv, kernel, c);
                }
                else
                {
                    for (var j = -1; j < 2; j++)
                    {
                        for (var i = -1; i < 2; i++)
                        {
                            var f = kernel[i + 1 + (j + 1) * 3];
                            var n = c;
                            if (y + j > 0 && y + j < YCells - 1 && x + i > 0 && x + i < XCells - 1 &&
                                !block[c + j * XCells + i])
                            {
                                n = c + j * XCells + i;
                            }

                            dx += vx[n] * f;
                            dy += vy[n] * f;
                            dp += pv[n] * f;
                        }
                    }
                }

                var tx = x - dx * AdvectionDistance;
                var ty = y - dy * AdvectionDistance;
                if ((MathF.Abs(dx * AdvectionDistance) > 1.0f || MathF.Abs(dy * AdvectionDistance) > 1.0f) &&
                    tx >= 2 && tx < XCells - 2 && ty >= 2 && ty < YCells - 2)
                {
                    TraceSource(x, y, dx, dy, false, ref tx, ref ty);
                }

                var si = (int) tx;
                var sj = (int) ty;
                tx -= si;
                ty -= sj;
                if (!block[c] && si >= 2 && si < XCells - 3 && sj >= 2 && sj < YCells - 3 && tx >= 0.0f && ty >= 0.0f)
                {
                    var s = sj * XCells + si;
                    dx *= 1.0f - Advection;
                    dy *= 1.0f - Advection;

                    dx += Advection * (1.0f - tx) * (1.0f - ty) * vx[s];
                    dy += Advection * (1.0f - tx) * (1.0f - ty) * vy[s];

                    dx += Advection * tx * (1.0f - ty) * vx[s + 1];
                    dy += Advection * tx * (1.0f - ty) * vy[s + 1];

                    dx += Advection * (1.0f - tx) * ty * vx[s + XCells];
                    dy += Advection * (1.0f - tx) * ty * vy[s + XCells];

                    dx += Advection * tx * ty * vx[s + XCells + 1];
                    dy += Advection * tx * ty * vy[s + XCells + 1];
                }

                if (x > 1 && x < XCells - 2 && y > 1 && y < YCells - 2)
                {
                    var w = spin[c];
                    var dwx = (MathF.Abs(spin[c + 1]) - MathF.Abs(spin[c - 1])) * 0.5f;
                    var dwy = (MathF.Abs(spin[c + XCells]) - MathF.Abs(spin[c - XCells])) * 0.5f;
                    var norm = (float) Math.Sqrt((double) dwx * dwx + (double) dwy * dwy);

                    dx += VorticityCoefficient / 5.0f * dwy / (norm + 0.001f) * w;
                    dy += VorticityCoefficient / 5.0f * -dwx / (norm + 0.001f) * w;
                }

                if (_sim.Walls[c] == PowderWall.Fan)
                {
                    dx += _sim.FanX[c];
                    dy += _sim.FanY[c];
                }

                _nextVx[c] = ClampPressure(dx);
                _nextVy[c] = ClampPressure(dy);
                _nextPressure[c] = ClampPressure(dp);
            }
        }

        (Vx, _nextVx) = (_nextVx, Vx);
        (Vy, _nextVy) = (_nextVy, Vy);
        (Pressure, _nextPressure) = (_nextPressure, Pressure);
    }

    /// <summary>The last step changed nothing.</summary>
    public bool Still { get; private set; }

    /// <summary>No pressure or wind anywhere and no fan, so the step would change nothing.</summary>
    private bool IsStill()
    {
        for (var c = 0; c < CellCount; c++)
        {
            if (Pressure[c] != 0 || Vx[c] != 0 || Vy[c] != 0)
                return false;
        }

        return _sim.Walls.AsSpan().IndexOf(PowderWall.Fan) < 0;
    }

    /// <summary>Lists what blocks air, or heat, and marks the cells beside it. Returns how many there are.</summary>
    private int FindBlocked(bool[]? air, byte[]? heat)
    {
        var rough = _rough;
        Array.Clear(rough);
        Array.Fill(rough, true, 0, XCells * 2);
        Array.Fill(rough, true, CellCount - XCells * 2, XCells * 2);
        for (var c = XCells * 2; c < CellCount - XCells * 2; c += XCells)
        {
            rough[c] = rough[c + 1] = rough[c + XCells - 2] = rough[c + XCells - 1] = true;
        }

        var count = 0;
        for (var c = 0; c < CellCount; c++)
        {
            if (!(air != null ? air[c] : (heat![c] & 0x8) != 0))
                continue;

            _blocked[count++] = c;
            var x = c % XCells;
            if (c < XCells || c >= CellCount - XCells || x == 0 || x == XCells - 1)
                continue;

            for (var n = c - XCells; n <= c + XCells; n += XCells)
            {
                rough[n - 1] = rough[n] = rough[n + 1] = true;
            }
        }

        return count;
    }

    /// <summary>A cell and its neighbours, weighted, added up in the original's order.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Smooth(float[] v, float[] kernel, int c)
    {
        var sum = v[c - XCells - 1] * kernel[0];
        sum += v[c - XCells] * kernel[1];
        sum += v[c - XCells + 1] * kernel[2];
        sum += v[c - 1] * kernel[3];
        sum += v[c] * kernel[4];
        sum += v[c + 1] * kernel[5];
        sum += v[c + XCells - 1] * kernel[6];
        sum += v[c + XCells] * kernel[7];
        sum += v[c + XCells + 1] * kernel[8];
        return sum;
    }

    private void DampEdge(int c)
    {
        Pressure[c] *= 0.8f;
        Vx[c] *= 0.9f;
        Vy[c] *= 0.9f;
    }

    /// <summary>Walks to where fast air came from, stopping short of a wall in between.</summary>
    private void TraceSource(int x, int y, float dx, float dy, bool heat, ref float tx, ref float ty)
    {
        float stepX, stepY;
        int limit;
        if (MathF.Abs(dx) > MathF.Abs(dy))
        {
            stepX = dx < 0.0f ? 1.0f : -1.0f;
            stepY = -dy / MathF.Abs(dx);
            limit = (int) MathF.Abs(dx * AdvectionDistance);
        }
        else
        {
            stepY = dy < 0.0f ? 1.0f : -1.0f;
            stepX = -dx / MathF.Abs(dy);
            limit = (int) MathF.Abs(dy * AdvectionDistance);
        }

        var farX = tx;
        var farY = ty;
        tx = x;
        ty = y;
        for (var step = 0; step < limit; step++)
        {
            tx += stepX;
            ty += stepY;
            var cx = (int) (tx + 0.5f);
            var cy = (int) (ty + 0.5f);
            if (cx >= 0 && cx < XCells && cy >= 0 && cy < YCells)
            {
                var c = cy * XCells + cx;
                if (heat ? (BlockHeat[c] & 0x8) == 0 : !BlockAir[c])
                    continue;
            }

            tx -= stepX;
            ty -= stepY;
            return;
        }

        tx = farX;
        ty = farY;
    }

    /// <summary>How fast the air turns, ignoring walls.</summary>
    public float VorticityAt(int y, int x)
    {
        if (x <= 1 || x >= XCells - 2 || y <= 1 || y >= YCells - 2)
            return 0.0f;

        var c = y * XCells + x;
        return (Vy[c + 1] - Vy[c - 1] - (Vx[c + XCells] - Vx[c - XCells])) * 0.5f;
    }

    private float Vorticity(int y, int x)
    {
        if (x <= 1 || x >= XCells - 2 || y <= 1 || y >= YCells - 2)
            return 0.0f;

        var c = y * XCells + x;
        var block = BlockAir;
        if (block[c])
            return 0.0f;

        var dvydx = block[c + 1] || block[c - 1] ? 0.0f : Vy[c + 1] - Vy[c - 1];
        var dvxdy = block[c + XCells] || block[c - XCells] ? 0.0f : Vx[c + XCells] - Vx[c - XCells];
        return (dvydx - dvxdy) * 0.5f;
    }

    private static float ClampPressure(float value)
    {
        if (value > MaxPressure)
            return MaxPressure;

        return value < MinPressure ? MinPressure : value;
    }
}
