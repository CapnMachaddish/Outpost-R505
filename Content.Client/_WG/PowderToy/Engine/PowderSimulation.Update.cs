// Ported from The Powder Toy (GPL-3.0), src/simulation/Simulation.cpp. See LICENSE.txt.

using System.Runtime.CompilerServices;
using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine;

public sealed partial class PowderSimulation
{
    // Reused for each particle, since the client sandbox has no stackalloc.
    private readonly int[] _around = new int[8];
    private readonly int[] _heatShare = new int[8];

    /// <summary>
    /// Ends the tick that is running after the particle it is at, for when its result isn't wanted any more. Some
    /// creations take half a minute a tick.
    /// </summary>
    public bool Stop;

    private void UpdateParticles()
    {
        var parts = Parts;
        var map = Map;
        var around = _around;
        var vx = Air.Vx;
        var vy = Air.Vy;
        var pressure = Air.Pressure;

        for (var i = 0; i < Active && !Stop; i++)
        {
            ref var part = ref parts[i];
            var type = part.Type;
            if (type == 0)
                continue;

            var x = (int) (part.X + 0.5f);
            var y = (int) (part.Y + 0.5f);
            if (x < Cell || y < Cell || x >= XRes - Cell || y >= YRes - Cell)
            {
                KillPart(i);
                continue;
            }

            var element = Elements[type];
            var properties = element.Properties;
            var cell = (y >> CellShift) * XCells + (x >> CellShift);
            var wall = Walls[cell];
            if (wall != 0)
            {
                if (IsWallDeadly(wall, cell, properties) && type is not (Pt.STKM or Pt.STKM2 or Pt.FIGH))
                {
                    KillPart(i);
                    continue;
                }

                if (wall == PowderWall.Stasis && WallPower[cell] < 8)
                    continue;

                if (wall == PowderWall.Detect && WallPower[cell] < 8)
                    SetEmap(x / Cell, y / Cell);
            }

            vx[cell] = vx[cell] * element.AirLoss + element.AirDrag * part.Vx;
            vy[cell] = vy[cell] * element.AirLoss + element.AirDrag * part.Vy;

            if (element.HotAir != 0)
            {
                if (type is Pt.GAS or Pt.NBLE)
                {
                    if (pressure[cell] < 3.5f)
                        pressure[cell] += 4.0f * element.HotAir * (3.5f - pressure[cell]);
                }
                else
                {
                    pressure[cell] += 4.0f * element.HotAir;
                }
            }

            // Down each column from left to right, the original's order. Counted without branches, for speed.
            var at = y * XRes + x;
            var r0 = map[at - XRes - 1];
            var r1 = map[at - 1];
            var r2 = map[at + XRes - 1];
            var r3 = map[at - XRes];
            var r4 = map[at + XRes];
            var r5 = map[at - XRes + 1];
            var r6 = map[at + 1];
            var r7 = map[at + XRes + 1];
            around[7] = r7;
            around[0] = r0;
            around[1] = r1;
            around[2] = r2;
            around[3] = r3;
            around[4] = r4;
            around[5] = r5;
            around[6] = r6;
            var space = Untyped(r0) + Untyped(r1) + Untyped(r2) + Untyped(r3) +
                        Untyped(r4) + Untyped(r5) + Untyped(r6) + Untyped(r7);
            var different = 8 - (Untyped(r0 ^ type) + Untyped(r1 ^ type) + Untyped(r2 ^ type) + Untyped(r3 ^ type) +
                                 Untyped(r4 ^ type) + Untyped(r5 ^ type) + Untyped(r6 ^ type) + Untyped(r7 ^ type));

            var gravityX = 0.0f;
            var gravityY = 0.0f;
            if ((properties & Props.Solid) == 0 && (element.Gravity != 0 || element.NewtonianGravity != 0))
                GetGravityField(x, y, element.Gravity, element.NewtonianGravity, out gravityX, out gravityY);

            if (type != Pt.SPNG || (part.Flags & FlagMovable) == 0)
            {
                part.Vx *= element.Loss;
                part.Vy *= element.Loss;
            }

            part.Vx += element.Advection * vx[cell] + gravityX;
            part.Vy += element.Advection * vy[cell] + gravityY;

            if (element.Diffusion != 0)
            {
                part.Vx += element.Diffusion * (2.0f * Random.Uniform01() - 1.0f);
                part.Vy += element.Diffusion * (2.0f * Random.Uniform01() - 1.0f);
            }

            var changed = TransitionPhase(i);
            if (part.Type == 0)
                continue;

            if (changed)
                element = Elements[part.Type];

            if (element.Update != null)
            {
                if (element.Update(this, i, x, y, space, different))
                    continue;

                x = (int) (part.X + 0.5f);
                y = (int) (part.Y + 0.5f);
            }

            if (Legacy)
                PowderElements.LegacyUpdate(this, i, x, y, space, different);

            if (part.Type == 0 || changed || part.Vx == 0 && part.Vy == 0)
                continue;

            MovementPhase(i, space, different, gravityX, gravityY);
        }
    }

    /// <summary>1 if a map entry has no type, or else 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Untyped(int entry) => (int) ((uint) ((entry & MapMask) - 1) >> 31);

    /// <summary>Whether a wall kills a particle found inside it.</summary>
    private bool IsWallDeadly(byte wall, int cell, uint properties)
    {
        return wall switch
        {
            PowderWall.Solid or PowderWall.Conductive or PowderWall.AllowAir or PowderWall.DestroyAll => true,
            PowderWall.AllowLiquid => (properties & Props.Liquid) == 0,
            PowderWall.AllowPowder => (properties & Props.Powder) == 0,
            PowderWall.AllowGas => (properties & Props.Gas) == 0,
            PowderWall.AllowEnergy => (properties & Props.Energy) == 0,
            PowderWall.Electric => WallPower[cell] == 0,
            _ => false,
        };
    }

    /// <summary>Pull at a pixel, for a particle with these gravity properties.</summary>
    public void GetGravityField(int x, int y, float particleGrav, float newtonGrav, out float gravityX, out float gravityY)
    {
        gravityX = 0;
        gravityY = 0;
        switch (GravityMode)
        {
            case GravVertical:
                gravityY = particleGrav;
                break;
            case GravRadial:
                var dx = (float) (x - XCentre);
                var dy = (float) (y - YCentre);
                if (dx != 0 || dy != 0)
                {
                    var distance = 0.01f - Hypot(dx, dy);
                    gravityX = particleGrav * (dx / distance);
                    gravityY = particleGrav * (dy / distance);
                }

                break;
            case GravCustom:
                gravityX = particleGrav * CustomGravityX;
                gravityY = particleGrav * CustomGravityY;
                break;
        }

        if (Gravity == null || newtonGrav == 0)
            return;

        var cell = y / Cell * XCells + x / Cell;
        gravityX += newtonGrav * GravityX[cell];
        gravityY += newtonGrav * GravityY[cell];
    }

    /// <summary>Finds where a particle is going, and the last clear place before anything in its way.</summary>
    private void PlanMove(int i, int x, int y, out int finalX, out int finalY, out float finalXf, out float finalYf,
        out int clearX, out int clearY, out float clearXf, out float clearYf)
    {
        ref var part = ref Parts[i];
        var type = part.Type;
        var vx = part.Vx;
        var vy = part.Vy;
        var speed = FMax(Abs(vx), Abs(vy));
        if (speed < MoveStep || float.IsNaN(speed))
        {
            clearX = x;
            clearY = y;
            clearXf = part.X;
            clearYf = part.Y;
            finalXf = clearXf + vx;
            finalYf = clearYf + vy;
            finalX = (int) (finalXf + 0.5f);
            finalY = (int) (finalYf + 0.5f);
            return;
        }

        if (speed > MaxVelocity)
        {
            vx *= MaxVelocity / speed;
            vy *= MaxVelocity / speed;
            speed = MaxVelocity;
        }

        var dx = vx * MoveStep / speed;
        var dy = vy * MoveStep / speed;
        finalXf = part.X;
        finalYf = part.Y;
        finalX = (int) (finalXf + 0.5f);
        finalY = (int) (finalYf + 0.5f);
        var startsInHole = InBounds(finalX, finalY) && IsClosedHole(finalX, finalY);
        while (true)
        {
            speed -= MoveStep;
            finalXf += dx;
            finalYf += dy;
            WrapEdges(ref finalXf, ref finalYf);
            finalX = (int) (finalXf + 0.5f);
            finalY = (int) (finalYf + 0.5f);
            if (speed <= 0.0f)
            {
                finalXf = part.X + vx;
                finalYf = part.Y + vy;
                WrapEdges(ref finalXf, ref finalYf);
                finalX = (int) (finalXf + 0.5f);
                finalY = (int) (finalYf + 0.5f);
                break;
            }

            // Stop at anything solid, at anything that eats particles, and for photons at any particle at all.
            var result = EvalMove(type, finalX, finalY);
            if (result == 0)
                break;

            var at = finalY * XRes + finalX;
            var cell = (finalY >> CellShift) * XCells + (finalX >> CellShift);
            if (result == 1 && CanMove[type * ElementCount + Typ(Map[at])] == 3 ||
                type == Pt.PHOT && Map[at] != 0 ||
                Walls[cell] == PowderWall.DestroyAll ||
                startsInHole != IsClosedHole(finalX, finalY))
            {
                break;
            }

            if (Walls[cell] == PowderWall.Detect && WallPower[cell] < 8)
                SetEmap(finalX / Cell, finalY / Cell);
        }

        clearXf = finalXf - dx;
        clearYf = finalYf - dy;
        clearX = (int) (clearXf + 0.5f);
        clearY = (int) (clearYf + 0.5f);
        part.Vx = vx;
        part.Vy = vy;
    }

    private bool IsClosedHole(int x, int y)
    {
        var cell = (y >> CellShift) * XCells + (x >> CellShift);
        return Walls[cell] == PowderWall.ElectricHole && WallPower[cell] == 0;
    }

    private void WrapEdges(ref float x, ref float y)
    {
        if (EdgeMode != EdgeLoop)
            return;

        if (!(x >= Cell - .5f && x < XRes - Cell - .5f))
            x = Remainder(x - Cell + .5f, XRes - Cell * 2.0f) + Cell - .5f;

        if (!(y >= Cell - .5f && y < YRes - Cell - .5f))
            y = Remainder(y - Cell + .5f, YRes - Cell * 2.0f) + Cell - .5f;
    }
}
