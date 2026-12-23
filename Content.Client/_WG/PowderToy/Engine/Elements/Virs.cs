// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/VIRS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Virs
{
    public static PowderElement Define() => new()
    {
        Name = "VIRS",
        Colour = 0xFE11F6,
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
        Hardness = 20,
        Weight = 31,
        HeatConduct = 251,
        Properties = Props.Liquid | Props.Deadly,
        CarriesTypeIn = 1U << FieldTmp2,
        LowTemperature = 305.0f,
        LowTemperatureTransition = Pt.VRSS,
        HighTemperature = 673.0f,
        HighTemperatureTransition = Pt.VRSG,
        Update = Virs.Update,
        Graphics = Graphics,
        Default =
        {
            Temp = 72.0f + 273.15f,
            Tmp4 = 250,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        //tmp3 measures how many frames until it is cured (0 if still actively spreading and not being cured)
        //tmp4 measures how many frames until it dies
        int rndstore = (int) sim.Random.Gen();
        if (parts[i].Tmp3 != 0)
        {
            parts[i].Tmp3 -= (rndstore & 0x1) != 0 ? 0 : 1;
            //has been cured, so change back into the original element
            if (parts[i].Tmp3 == 0)
            {
                sim.PartChangeType(i, x, y, parts[i].Tmp2);
                parts[i].Tmp2 = 0;
                parts[i].Tmp3 = 0;
                parts[i].Tmp4 = 0;
            }
            return false;
            //cured virus is never in below code
        }
        //decrease tmp4 so it slowly dies
        if (parts[i].Tmp4 != 0)
        {
            if ((rndstore & 0x7) == 0 && --parts[i].Tmp4 <= 0)
            {
                sim.KillPart(i);
                return true;
            }
            rndstore >>= 3;
        }

        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;

                    //spread "being cured" state
                    if (parts[Id(r)].Tmp3 != 0 && (Typ(r) == Pt.VIRS || Typ(r) == Pt.VRSS || Typ(r) == Pt.VRSG))
                    {
                        parts[i].Tmp3 = parts[Id(r)].Tmp3 + ((rndstore & 0x3) != 0 ? 2 : 1);
                        return false;
                    }
                    //soap cures virus
                    else if (Typ(r) == Pt.SOAP)
                    {
                        parts[i].Tmp3 += 10;
                        if ((rndstore & 0x3) == 0)
                            sim.KillPart(Id(r));
                        return false;
                    }
                    else if (Typ(r) == Pt.PLSM)
                    {
                        if (surroundSpace != 0 && sim.Random.Chance(10 + (int) sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell], 100))
                        {
                            //@ VIRS/VRSS/VRSG + PLSM -> 2xPLSM
                            sim.CreatePart(i, x, y, Pt.PLSM);
                            return true;
                        }
                    }
                    //transforms things into virus here
                    else if (Typ(r) != Pt.VIRS && Typ(r) != Pt.VRSS && Typ(r) != Pt.VRSG && Typ(r) != Pt.DMND && Typ(r) != Pt.BASE)
                    {
                        if ((rndstore & 0x7) == 0)
                        {
                            parts[Id(r)].Tmp2 = Typ(r);
                            parts[Id(r)].Tmp3 = 0;
                            if (parts[i].Tmp4 != 0)
                                parts[Id(r)].Tmp4 = parts[i].Tmp4 + 1;
                            else
                                parts[Id(r)].Tmp4 = 0;
                            if (parts[Id(r)].Temp < 305.0f)
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.VRSS);
                            else if (parts[Id(r)].Temp > 673.0f)
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.VRSG);
                            else
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.VIRS);
                        }
                        rndstore >>= 3;
                    }
                    //protons make VIRS last forever
                    else if (Typ(sim.Photons[(y + ry) * XRes + x + rx]) == Pt.PROT)
                    {
                        parts[i].Tmp4 = 0;
                    }
                }
                //reset rndstore only once, halfway through
                else if (rx == 0 && ry == 0)
                    rndstore = (int) sim.Random.Gen();
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.Mode |= PixelMode.Blur;
        look.Mode |= PixelMode.NoDecoration;
    }
}
