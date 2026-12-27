// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/ELEC.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Elec
{
    public static PowderElement Define() => new()
    {
        Name = "ELEC",
        Colour = 0xDFEFFF,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 1.00f,
        Loss = 1.00f,
        Collision = -0.99f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = -1,
        HeatConduct = 251,
        Properties = Props.Energy | Props.Deadly | Props.LifeDec | Props.LifeKillDec,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Temp = RoomTemp + 200.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                var r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0)
                    r = sim.Photons[(y + ry) * XRes + x + rx];
                if (r == 0)
                    continue;
                var rt = Typ(r);
                switch (rt)
                {
                case Pt.GLAS:
                    for (var rrx = -1; rrx <= 1; rrx++)
                    {
                        for (var rry = -1; rry <= 1; rry++)
                        {
                            if (x + rx + rrx >= 0 && y + ry + rry >= 0 && x + rx + rrx < XRes && y + ry + rry < YRes) {
                                //@ ELEC + GLAS -> EMBR + GLAS
                                var nb = sim.CreatePart(-1, x + rx + rrx, y + ry + rry, Pt.EMBR);
                                if (nb != -1) {
                                    parts[nb].Tmp = 0;
                                    parts[nb].Life = 50;
                                    parts[nb].Temp = parts[i].Temp * 0.8f;
                                    parts[nb].Vx = (float) sim.Random.Between(-10, 10);
                                    parts[nb].Vy = (float) sim.Random.Between(-10, 10);
                                }
                            }
                        }
                    }
                    sim.KillPart(i);
                    return true;
                case Pt.LCRY:
                    parts[Id(r)].Tmp2 = sim.Random.Between(5, 9);
                    break;
                case Pt.WATR:
                case Pt.DSTW:
                case Pt.SLTW:
                case Pt.CBNW:
                    //@ ELEC + WATR/DSTW/SLTW/CBNW -> O2/H2
                    if (sim.Random.Chance(1, 3))
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.O2);
                    else
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.H2);
                    sim.KillPart(i);
                    return true;
                case Pt.PROT: // this is the correct reaction, not NEUT, but leaving NEUT in anyway
                    if ((parts[Id(r)].Tmp2 & 0x1) != 0)
                        break;
                    goto case Pt.NEUT;
                case Pt.NEUT:
                    //@ ELEC + PROT/NEUT -> H2
                    sim.PartChangeType(Id(r), x + rx, y + ry, Pt.H2);
                    parts[Id(r)].Life = 0;
                    parts[Id(r)].Ctype = 0;
                    sim.KillPart(i);
                    break;
                case Pt.DEUT:
                    if (parts[Id(r)].Life < 6000)
                        parts[Id(r)].Life += 1;
                    parts[Id(r)].Temp = 0;
                    sim.KillPart(i);
                    return true;
                case Pt.EXOT:
                    parts[Id(r)].Tmp2 += 5;
                    parts[Id(r)].Life = 1000;
                    break;
                case Pt.RSST: //Destroy RSST
                    if (rx == 0 && ry == 0)
                    {
                        sim.KillPart(Id(r));
                        sim.KillPart(i);

                        return true;
                    }
                    break;
                case Pt.NONE: //seems to speed up ELEC even if it isn't used
                    break;
                default:
                    if ((elements[rt].Properties & Props.Conducts) != 0 && (rt != Pt.NBLE || parts[i].Temp < 2273.15))
                    {
                        sim.CreatePart(-1, x + rx, y + ry, Pt.SPRK);
                        sim.KillPart(i);
                        return true;
                    }
                    break;
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.FireAlpha = 70;
        look.FireRed = look.Red;
        look.FireGreen = look.Green;
        look.FireBlue = look.Blue;

        look.Mode |= PixelMode.FireAdd;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        float a = sim.Random.Between(0, 359) * MathF.PI / 180.0f;
        sim.Parts[i].Life = 680;
        sim.Parts[i].Vx = 2.0f * Cos(a);
        sim.Parts[i].Vy = 2.0f * Sin(a);
    }
}
