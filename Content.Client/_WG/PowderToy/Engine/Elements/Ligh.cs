// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LIGH.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Ligh
{
    public static PowderElement Define() => new()
    {
        Name = "LIGH",
        Colour = 0xFFFFC0,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
    };

    private const float LightingPower = 0.65f;

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        /*
        * tmp2:
        * 0 - bending
        * 1 - bending (particle order deferred)
        * 2 - branching
        * 3 - branching (particle order deferred)
        * 4 - first pixel
        * 5+ normal segment. Starts at 8, counts down and is removed at 5
        *
        * life - power of lightning, influences reaction strength and segment length
        *
        * tmp - angle of lighting, measured in degrees counterclockwise from the positive x direction
        */
        var powderful = (int) (parts[i].Temp * (1 + parts[i].Life / 40) * LightingPower);
        //Element_FIRE::Update(UPDATE_FUNC_SUBCALL_ARGS);
        if (sim.AmbientHeat)
        {
            sim.Air.Heat[y / Cell * XCells + x / Cell] += powderful / 50;
            if (sim.Air.Heat[y / Cell * XCells + x / Cell] > MaxTemp)
                sim.Air.Heat[y / Cell * XCells + x / Cell] = MaxTemp;
            // If the LIGH was so powerful that it overflowed hv, set to max temp
            else if (sim.Air.Heat[y / Cell * XCells + x / Cell] < 0)
                sim.Air.Heat[y / Cell * XCells + x / Cell] = MaxTemp;
        }

        var elements = sim.Elements;
        for (var rx2 = -2; rx2 <= 2; rx2++)
        {
            for (var ry2 = -2; ry2 <= 2; ry2++)
            {
                if (rx2 != 0 || ry2 != 0)
                {
                    var r = pmap[(y + ry2) * XRes + x + rx2];
                    if (r == 0)
                        continue;
                    var rt = Typ(r);
                    if ((surroundSpace != 0 || elements[rt].Explosive != 0) &&
                        (rt != Pt.SPNG || parts[Id(r)].Life == 0) &&
                        elements[rt].Flammable != 0 && sim.Random.Chance(elements[rt].Flammable + (int) (sim.Air.Pressure[(y + ry2) / Cell * XCells + (x + rx2) / Cell] * 10.0f), 1000))
                    {
                        //@ LIGH + flammable -> LIGH + FIRE
                        sim.PartChangeType(Id(r), x + rx2, y + ry2, Pt.FIRE);
                        parts[Id(r)].Temp = Restrict(elements[Pt.FIRE].Default.Temp + (elements[rt].Flammable / 2), MinTemp, MaxTemp);
                        parts[Id(r)].Life = sim.Random.Between(180, 259);
                        parts[Id(r)].Tmp = parts[Id(r)].Ctype = 0;
                        if (elements[rt].Explosive != 0)
                            sim.Air.Pressure[y / Cell * XCells + x / Cell] += 0.25f * Cfds;
                    }
                    switch (rt)
                    {
                    case Pt.LIGH:
                    case Pt.TESC:
                        continue;
                    case Pt.CLNE:
                    case Pt.THDR:
                    case Pt.DMND:
                    case Pt.FIRE:
                        parts[Id(r)].Temp = Restrict(parts[Id(r)].Temp + powderful / 10, MinTemp, MaxTemp);
                        continue;
                    case Pt.DEUT:
                    case Pt.PLUT:
                        parts[Id(r)].Temp = Restrict(parts[Id(r)].Temp + powderful, MinTemp, MaxTemp);
                        sim.Air.Pressure[y / Cell * XCells + x / Cell] = Restrict(sim.Air.Pressure[y / Cell * XCells + x / Cell] + powderful / 35, MinPressure, MaxPressure);
                        if (sim.Random.Chance(1, 3))
                        {
                            //@ LIGH + DEUT/PLUT -> LIGH + NEUT
                            sim.PartChangeType(Id(r), x + rx2, y + ry2, Pt.NEUT);
                            parts[Id(r)].Life = sim.Random.Between(480, 959);
                            parts[Id(r)].Vx = (float) sim.Random.Between(-5, 5);
                            parts[Id(r)].Vy = (float) sim.Random.Between(-5, 5);
                        }
                        break;
                    case Pt.COAL:
                    case Pt.BCOL:
                        if (parts[Id(r)].Life > 100)
                            parts[Id(r)].Life = 99;
                        break;
                    case Pt.STKM:
                        if (sim.Player.Elem != Pt.LIGH)
                            parts[Id(r)].Life -= powderful / 100;
                        break;
                    case Pt.STKM2:
                        if (sim.Player2.Elem != Pt.LIGH)
                            parts[Id(r)].Life -= powderful / 100;
                        break;
                    case Pt.HEAC:
                        parts[Id(r)].Temp = Restrict(parts[Id(r)].Temp + powderful / 10, MinTemp, MaxTemp);
                        if (parts[Id(r)].Temp > elements[Pt.HEAC].HighTemperature)
                        {
                            //@ LIGH + HEAC -> LIGH + LAVA(HEAC)
                            sim.PartChangeType(Id(r), x + rx2, y + ry2, Pt.LAVA);
                            parts[Id(r)].Ctype = Pt.HEAC;
                        }
                        break;
                    default:
                        break;
                    }
                    if ((elements[Typ(r)].Properties & Props.Conducts) != 0 && parts[Id(r)].Life == 0)
                        sim.CreatePart(Id(r), x + rx2, y + ry2, Pt.SPRK);
                    sim.Air.Pressure[y / Cell * XCells + x / Cell] = Restrict(sim.Air.Pressure[y / Cell * XCells + x / Cell] + powderful / 400, MinPressure, MaxPressure);
                    if (!sim.IsHeatInsulator(parts[Id(r)])) parts[Id(r)].Temp = Restrict((float) (parts[Id(r)].Temp + powderful / 1.3), MinTemp, MaxTemp);
                }
            }
        }
        // Deferred branch or bend; or in removal countdown stage
        if (parts[i].Tmp2 == 1 || parts[i].Tmp2 == 3 || (parts[i].Tmp2 >= 6 && parts[i].Tmp2 <= 8))
        {
            // Probably set via console, make sure it doesn't stick around forever
            if (parts[i].Tmp2 >= 9)
                parts[i].Tmp2 = 7;
            else
                parts[i].Tmp2--;
            return false;
        }
        if (parts[i].Tmp2 == 5 || parts[i].Life <= 1)
        {
            sim.KillPart(i);
            return true;
        }
        var angle = (float) ((parts[i].Tmp + sim.Random.Between(-30, 30)) % 360);
        var multipler = (int) (parts[i].Life * 1.5) + sim.Random.Between(0, parts[i].Life);
        var rx = (int) (Math.Cos(angle * MathF.PI / 180) * multipler);
        var ry = (int) (-Math.Sin(angle * MathF.PI / 180) * multipler);
        CreateLinePar(sim, x, y, x + rx, y + ry, Pt.LIGH, parts[i].Temp, parts[i].Life, (int) angle, parts[i].Tmp2, i);
        if (parts[i].Tmp2 == 2)// && pNear == -1)
        {
            var angle2 = (float) (((int) angle + sim.Random.Between(-100, 100)) % 360);
            rx = (int) (Math.Cos(angle2 * MathF.PI / 180) * multipler);
            ry = (int) (-Math.Sin(angle2 * MathF.PI / 180) * multipler);
            CreateLinePar(sim, x, y, x + rx, y + ry, Pt.LIGH, parts[i].Temp, parts[i].Life, (int) angle2, parts[i].Tmp2, i);
        }

        parts[i].Tmp2 = 7;
        return false;
    }

    public static bool CreateLIGH(PowderSimulation sim, int x, int y, int c, float temp, int life, int tmp, int tmp2, bool last, int i)
    {
        int p = sim.CreatePart(-1, x, y, c);
        if (p != -1)
        {
            sim.Parts[p].Temp = (float) temp;
            sim.Parts[p].Tmp = tmp;
            sim.Parts[p].Dcolour = sim.Parts[i].Dcolour;
            if (last)
            {
                int nextSegmentLife = (int) (life / 1.5 - sim.Random.Between(0, 1));
                sim.Parts[p].Life = nextSegmentLife;
                if (nextSegmentLife > 1)
                {
                    // Decide whether to branch or to bend
                    bool doBranch = sim.Random.Chance(7, 10);
                    sim.Parts[p].Tmp2 = (doBranch ? 2 : 0) + (p > i && tmp2 != 4 ? 1 : 0);
                }
                // Not enough energy to continue
                else
                {
                    sim.Parts[p].Tmp2 = 7 + (p > i ? 1 : 0);
                }
            }
            else
            {
                sim.Parts[p].Life = life;
                sim.Parts[p].Tmp2 = 7 + (p > i ? 1 : 0);
            }
        }
        else if (x >= 0 && x < XRes && y >= 0 && y < YRes)
        {
            int r = sim.Map[y * XRes + x];
            if (((Typ(r) == Pt.VOID || (Typ(r) == Pt.PVOD && sim.Parts[Id(r)].Life >= 10)) && (sim.Parts[Id(r)].Ctype == 0 || ((sim.Parts[Id(r)].Ctype == c) ? 1 : 0) != (sim.Parts[Id(r)].Tmp & 1))) || Typ(r) == Pt.BHOL || Typ(r) == Pt.NBHL) // VOID, PVOD, VACU, and BHOL eat LIGH here
                return true;
        }
        else return true;
        return false;
    }

    public static void CreateLinePar(PowderSimulation sim, int x1, int y1, int x2, int y2, int c, float temp, int life, int tmp, int tmp2, int i)
    {
        bool reverseXY = Abs(y2 - y1) > Abs(x2 - x1), back = false;
        int x, y, dx, dy, Ystep;
        float e = 0.0f, de;
        if (reverseXY)
        {
            y = x1;
            x1 = y1;
            y1 = y;
            y = x2;
            x2 = y2;
            y2 = y;
        }
        if (x1 > x2)
            back = true;
        dx = x2 - x1;
        dy = Abs(y2 - y1);
        if (dx != 0)
            de = dy / (float) dx;
        else
            de = 0.0f;
        y = y1;
        Ystep = (y1 < y2) ? 1 : -1;
        if (!back)
        {
            for (x = x1; x <= x2; x++)
            {
                bool ret;
                if (reverseXY)
                    ret = CreateLIGH(sim, y, x, c, temp, life, tmp, tmp2, x == x2, i);
                else
                    ret = CreateLIGH(sim, x, y, c, temp, life, tmp, tmp2, x == x2, i);
                if (ret)
                    return;

                e += de;
                if (e >= 0.5f)
                {
                    y += Ystep;
                    e -= 1.0f;
                }
            }
        }
        else
        {
            for (x = x1; x >= x2; x--)
            {
                bool ret;
                if (reverseXY)
                    ret = CreateLIGH(sim, y, x, c, temp, life, tmp, tmp2, x == x2, i);
                else
                    ret = CreateLIGH(sim, x, y, c, temp, life, tmp, tmp2, x == x2, i);
                if (ret)
                    return;

                e += de;
                if (e <= -0.5f)
                {
                    y += Ystep;
                    e += 1.0f;
                }
            }
        }
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.FireAlpha = 120;
        look.FireRed = look.Red = 235;
        look.FireGreen = look.Green = 245;
        look.FireBlue = look.Blue = 255;
        look.Mode |= PixelMode.Glow | PixelMode.FireAdd | PixelMode.DecorateFire;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        float gx, gy, gsize;
        if (v >= 0)
        {
            if (v > 55)
                v = 55;
            sim.Parts[i].Life = v;
        }
        else
            sim.Parts[i].Life = 30;
        sim.Parts[i].Temp = sim.Parts[i].Life * 150.0f; // temperature of the lightning shows the power of the lightning
        sim.GetGravityField(x, y, 1.0f, 1.0f, out gx, out gy);
        gsize = gx * gx + gy * gy;
        if (gsize < 0.0016f)
        {
            float angle = sim.Random.Between(0, 6283) * 0.001f; //(in radians, between 0 and 2*pi)
            gsize = Sqrt(gsize);
            // randomness in weak gravity fields (more randomness with weaker fields)
            gx += Cos(angle) * (0.04f - gsize);
            gy += Sin(angle) * (0.04f - gsize);
        }
        sim.Parts[i].Tmp = ((int) (Atan2(-gy, gx) * 180.0f / MathF.PI) + sim.Random.Between(-20, 20) + 360) % 360;
        sim.Parts[i].Tmp2 = 4;
    }
}
