// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GEL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Gel
{
    public static PowderElement Define() => new()
    {
        Name = "GEL",
        Colour = 0xFF9900,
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
        Properties = Props.Liquid | Props.LifeDec | Props.NeutronPenetrate,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        if (parts[i].Tmp > 100)
            parts[i].Tmp = 100;
        if (parts[i].Tmp < 0)
            parts[i].Tmp = 0;
        int absorbChanceDenom = parts[i].Tmp * 10 + 500;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var gel = false;
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    var rt = Typ(r);
                    //Desaturation
                    switch (rt)
                    {
                    case Pt.WATR:
                    case Pt.DSTW:
                    case Pt.FRZW:
                        if (parts[i].Tmp < 100 && sim.Random.Chance(500, (uint) absorbChanceDenom))
                        {
                            parts[i].Tmp++;
                            sim.KillPart(Id(r));
                        }
                        break;
                    case Pt.PSTE:
                        if (parts[i].Tmp < 100 && sim.Random.Chance(20, (uint) absorbChanceDenom))
                        {
                            parts[i].Tmp++;
                            //@ GEL + PSTE -> GEL + CLST
                            sim.CreatePart(Id(r), x + rx, y + ry, Pt.CLST);
                        }
                        break;
                    case Pt.SLTW:
                        if (parts[i].Tmp < 100 && sim.Random.Chance(50, (uint) absorbChanceDenom))
                        {
                            parts[i].Tmp++;
                            //@ GEL + SLTW -> GEL + SALT
                            if (sim.Random.Chance(3, 4))
                                sim.KillPart(Id(r));
                            else
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SALT);
                        }
                        break;
                    case Pt.CBNW:
                        if (parts[i].Tmp < 100 && sim.Random.Chance(100, (uint) absorbChanceDenom))
                        {
                            parts[i].Tmp++;
                            //@ GEL + CBNW -> GEL + CO2
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.CO2);
                        }
                        break;
                    case Pt.SPNG:
                        // Concentration diffusion
                        if (parts[Id(r)].Life > 0 && parts[i].Tmp < 100 && (parts[Id(r)].Life + 1) > parts[i].Tmp)
                        {
                            // SPNG -> GEL
                            parts[Id(r)].Life--;
                            parts[i].Tmp++;
                        }
                        else if (parts[i].Tmp > 0 && (parts[Id(r)].Life + 1) < parts[i].Tmp)
                        {
                            // SPNG <- GEL (saturation limit of SPNG is ignored here)
                            parts[Id(r)].Life++;
                            parts[i].Tmp--;
                        }
                        break;
                    case Pt.GEL:
                        if ((parts[Id(r)].Tmp + 1) < parts[i].Tmp)
                        {
                            parts[Id(r)].Tmp++;
                            parts[i].Tmp--;
                        }
                        gel = true;
                        break;
                    case Pt.BASE:
                        // Base absorbs water from gel
                        if (parts[i].Tmp > 0 && parts[Id(r)].Life > 1)
                        {
                            // BASE <- GEL
                            parts[Id(r)].Life--;
                            parts[i].Tmp--;
                        }
                        break;
                    default:
                        break;
                    }
                    float dx, dy;
                    dx = parts[i].X - parts[Id(r)].X;
                    dy = parts[i].Y - parts[Id(r)].Y;

                    //Stickiness
                    if ((dx * dx + dy * dy) > 1.5 && (gel || elements[rt].Falldown == 0 || (Math.Abs((float) rx) < 2 && Math.Abs((float) ry) < 2)))
                    {
                        float per, nd;
                        nd = (float) (dx * dx + dy * dy - 0.5);
                        per = (float) (5 * (1 - parts[i].Tmp / 100) * (nd / (dx * dx + dy * dy + nd) - 0.5));
                        if ((elements[rt].Properties & Props.Liquid) != 0)
                            per *= 0.1f;
                        dx *= per; dy *= per;
                        parts[i].Vx += dx;
                        parts[i].Vy += dy;
                        if ((elements[rt].Properties & Props.Powder) != 0 || rt == Pt.GOO)
                        {
                            parts[Id(r)].Vx -= dx;
                            parts[Id(r)].Vy -= dy;
                        }
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int q = cpart.Tmp;
        look.Red = q * (32 - 255) / 120 + 255;
        look.Green = q * (48 - 186) / 120 + 186;
        look.Blue = q * 208 / 120;
        look.Mode |= PixelMode.Blur;
    }
}
