// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SOAP.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Soap
{
    public static PowderElement Define() => new()
    {
        Name = "SOAP",
        Colour = 0xF5F5DC,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.6f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Hardness = 19,
        Weight = 35,
        HeatConduct = 29,
        Properties = Props.Liquid | Props.NeutronPenetrate | Props.LifeDec,
        Update = Update,
        Graphics = Graphics,
        ChangeType = ChangeType,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
            Tmp = -1,
            Tmp2 = -1,
        },
    };

    public static void NeighourLoop(PowderSimulation sim, ref float dx, ref float dy)
    {
        if (sim.EdgeMode == EdgeLoop)
        {
            if (dx >= (XRes / 2 - Cell)) dx -= XRes - 2 * Cell;
            if (dy >= (YRes / 2 - Cell)) dy -= YRes - 2 * Cell;
            if (dx < -(XRes / 2 - Cell)) dx += XRes - 2 * Cell;
            if (dy < -(YRes / 2 - Cell)) dy += YRes - 2 * Cell;
        }
    }

    public static bool ValidIndex(int i)
    {
        return i >= 0 && i < MaxParticles;
    }

    public static void Detach(PowderSimulation sim, int i)
    {
        if ((sim.Parts[i].Ctype & 2) == 2 && ValidIndex(sim.Parts[i].Tmp) && sim.Parts[sim.Parts[i].Tmp].Type == Pt.SOAP)
        {
            if ((sim.Parts[sim.Parts[i].Tmp].Ctype & 4) == 4)
                sim.Parts[sim.Parts[i].Tmp].Ctype ^= 4;
        }

        if ((sim.Parts[i].Ctype & 4) == 4 && ValidIndex(sim.Parts[i].Tmp2) && sim.Parts[sim.Parts[i].Tmp2].Type == Pt.SOAP)
        {
            if ((sim.Parts[sim.Parts[i].Tmp2].Ctype & 2) == 2)
                sim.Parts[sim.Parts[i].Tmp2].Ctype ^= 2;
        }

        sim.Parts[i].Ctype = 0;
    }

    public static void Attach(Particle[] parts, int i1, int i2)
    {
        if ((parts[i2].Ctype & 4) == 0)
        {
            parts[i1].Ctype |= 2;
            parts[i1].Tmp = i2;

            parts[i2].Ctype |= 4;
            parts[i2].Tmp2 = i1;
        }
        else if ((parts[i2].Ctype & 2) == 0)
        {
            parts[i1].Ctype |= 4;
            parts[i1].Tmp2 = i2;

            parts[i2].Ctype |= 2;
            parts[i2].Tmp = i1;
        }
    }

    private const float Freezing = 248.15f;
    private const float Blend = 0.85f;

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        //0x01 - bubble on/off
        //0x02 - first mate yes/no
        //0x04 - "back" mate yes/no

        var elements = sim.Elements;
        if ((parts[i].Ctype & 1) != 0)
        {
            // reset invalid SOAP links
            if (!ValidIndex(parts[i].Tmp) || !ValidIndex(parts[i].Tmp2))
            {
                parts[i].Tmp = parts[i].Tmp2 = parts[i].Ctype = 0;
                return false;
            }
            if (parts[i].Temp > Freezing)
            {
                if (parts[i].Life <= 0)
                {
                    //if only connected on one side
                    if ((parts[i].Ctype & 6) != 6 && (parts[i].Ctype & 6) != 0)
                    {
                        int target = i;
                        //break entire bubble in a loop
                        while ((parts[target].Ctype & 6) != 6 && (parts[target].Ctype & 6) != 0 && parts[target].Type == Pt.SOAP)
                        {
                            if ((parts[target].Ctype & 2) != 0)
                            {
                                target = parts[target].Tmp;
                                if (!ValidIndex(target))
                                {
                                    break;
                                }
                                Soap.Detach(sim, target);
                            }
                            if ((parts[target].Ctype & 4) != 0)
                            {
                                target = parts[target].Tmp2;
                                if (!ValidIndex(target))
                                {
                                    break;
                                }
                                Soap.Detach(sim, target);
                            }
                        }
                    }
                    if ((parts[i].Ctype & 6) != 6)
                        parts[i].Ctype = 0;
                    if (ValidIndex(parts[i].Tmp) && (parts[i].Ctype & 6) == 6 && (parts[parts[i].Tmp].Ctype & 6) == 6 && parts[parts[i].Tmp].Tmp == i)
                        Soap.Detach(sim, i);
                }
                parts[i].Vy = (parts[i].Vy - 0.1f) * 0.5f;
                parts[i].Vx *= 0.5f;
            }
            if ((parts[i].Ctype & 2) == 0)
            {
                for (var rx = -2; rx <= 2; rx++)
                {
                    for (var ry = -2; ry <= 2; ry++)
                    {
                        if (rx != 0 || ry != 0)
                        {
                            var r = pmap[(y + ry) * XRes + x + rx];
                            if (r == 0)
                                continue;
                            if (parts[Id(r)].Type == Pt.SOAP && (parts[Id(r)].Ctype & 1) != 0 && (parts[Id(r)].Ctype & 4) == 0)
                                Attach(parts, i, Id(r));
                        }
                    }
                }
            }
            else
            {
                if (parts[i].Life <= 0)
                {
                    for (var rx = -2; rx <= 2; rx++)
                    {
                        for (var ry = -2; ry <= 2; ry++)
                        {
                            if (rx != 0 || ry != 0)
                            {
                                var r = pmap[(y + ry) * XRes + x + rx];
                                if (r == 0 && sim.Walls[(y + ry) / Cell * XCells + (x + rx) / Cell] == 0)
                                    continue;
                                if (parts[i].Temp > Freezing)
                                {
                                    if (sim.Walls[(y + ry) / Cell * XCells + (x + rx) / Cell] != 0
                                        || (r != 0 && (elements[Typ(r)].Properties & Props.Gas) == 0
                                        && Typ(r) != Pt.SOAP && Typ(r) != Pt.GLAS))
                                    {
                                        Soap.Detach(sim, i);
                                        continue;
                                    }
                                }
                                if (Typ(r) == Pt.SOAP)
                                {
                                    if (parts[Id(r)].Ctype == 1)
                                    {
                                        int buf = parts[i].Tmp;

                                        parts[i].Tmp = Id(r);
                                        if (ValidIndex(buf) && parts[buf].Type == Pt.SOAP)
                                            parts[buf].Tmp2 = Id(r);
                                        parts[Id(r)].Tmp2 = i;
                                        parts[Id(r)].Tmp = buf;
                                        parts[Id(r)].Ctype = 7;
                                    }
                                    else if (parts[Id(r)].Ctype == 7 && parts[i].Tmp != Id(r) && parts[i].Tmp2 != Id(r))
                                    {
                                        if (ValidIndex(parts[i].Tmp) && parts[parts[i].Tmp].Type == Pt.SOAP)
                                            parts[parts[i].Tmp].Tmp2 = parts[Id(r)].Tmp2;
                                        if (ValidIndex(parts[Id(r)].Tmp2) && parts[parts[Id(r)].Tmp2].Type == Pt.SOAP)
                                            parts[parts[Id(r)].Tmp2].Tmp = parts[i].Tmp;
                                        parts[Id(r)].Tmp2 = i;
                                        parts[i].Tmp = Id(r);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            if ((parts[i].Ctype & 2) != 0 && ValidIndex(parts[i].Tmp))
            {
                float d, dx, dy;
                dx = parts[i].X - parts[parts[i].Tmp].X;
                dy = parts[i].Y - parts[parts[i].Tmp].Y;
                Soap.NeighourLoop(sim, ref dx, ref dy);
                d = (float) (9 / (Math.Pow(dx, 2) + Math.Pow(dy, 2) + 9) - 0.5);
                parts[parts[i].Tmp].Vx -= dx * d;
                parts[parts[i].Tmp].Vy -= dy * d;
                parts[i].Vx += dx * d;
                parts[i].Vy += dy * d;
                if ((parts[parts[i].Tmp].Ctype & 2) != 0 && (parts[parts[i].Tmp].Ctype & 1) != 0
                        && ValidIndex(parts[parts[i].Tmp].Tmp)
                        && (parts[parts[parts[i].Tmp].Tmp].Ctype & 2) != 0 && (parts[parts[parts[i].Tmp].Tmp].Ctype & 1) != 0)
                {
                    int ii = parts[parts[parts[i].Tmp].Tmp].Tmp;
                    if (ValidIndex(ii))
                    {
                        dx = parts[ii].X - parts[parts[i].Tmp].X;
                        dy = parts[ii].Y - parts[parts[i].Tmp].Y;
                        Soap.NeighourLoop(sim, ref dx, ref dy);
                        d = (float) (81 / (Math.Pow(dx, 2) + Math.Pow(dy, 2) + 81) - 0.5);
                        parts[parts[i].Tmp].Vx -= dx * d * 0.5f;
                        parts[parts[i].Tmp].Vy -= dy * d * 0.5f;
                        parts[ii].Vx += dx * d * 0.5f;
                        parts[ii].Vy += dy * d * 0.5f;
                    }
                }
            }
        }
        else
        {
            if (sim.Air.Pressure[y / Cell * XCells + x / Cell] > 0.5f || sim.Air.Pressure[y / Cell * XCells + x / Cell] < (-0.5f))
            {
                parts[i].Ctype = 1;
                parts[i].Life = 10;
            }

            //SOAP+OIL foam effect
            for (var rx = -2; rx < 3; rx++)
                for (var ry = -2; ry < 3; ry++)
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if (Typ(r) == Pt.OIL)
                        {
                            float ax, ay, gx, gy;

                            sim.GetGravityField(x, y, elements[Pt.SOAP].Gravity, 1.0f, out gx, out gy);

                            ax = ((parts[i].Vx - gx) * 0.5f + parts[Id(r)].Vx) / 2;
                            ay = ((parts[i].Vy - gy) * 0.5f + parts[Id(r)].Vy) / 2;
                            parts[i].Vx = parts[Id(r)].Vx = ax;
                            parts[i].Vy = parts[Id(r)].Vy = ay;
                        }
                    }
        }
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) != Pt.SOAP)
                    {
                        var tr = (float) ((parts[Id(r)].Dcolour >> 16) & 0xFF);
                        var tg = (float) ((parts[Id(r)].Dcolour >> 8) & 0xFF);
                        var tb = (float) (parts[Id(r)].Dcolour & 0xFF);
                        var ta = (float) ((parts[Id(r)].Dcolour >> 24) & 0xFF);
                        var nr = (int) (tr * Blend);
                        var ng = (int) (tg * Blend);
                        var nb = (int) (tb * Blend);
                        var na = (int) (ta * Blend);
                        parts[Id(r)].Dcolour = (uint) (nr << 16 | ng << 8 | nb | na << 24);
                    }
                }
            }
        }

        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.Mode |= PixelMode.Lines | PixelMode.Blur;
    }

    public static void ChangeType(PowderSimulation sim, int i, int x, int y, int from, int to)
    {
        if (from == Pt.SOAP && to != Pt.SOAP)
        {
            Soap.Detach(sim, i);
        }
    }
}
