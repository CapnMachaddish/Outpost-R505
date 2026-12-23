// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/DSTW.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Dstw
{
    public static PowderElement Define() => new()
    {
        Name = "DSTW",
        Colour = 0x1020C0,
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
        Weight = 30,
        HeatConduct = 23,
        Properties = Props.Liquid | Props.NeutronPass | Props.PhotonPass,
        LowTemperature = 273.15f,
        LowTemperatureTransition = Pt.ICEI,
        HighTemperature = 373.0f,
        HighTemperatureTransition = Pt.WTRV,
        Update = Update,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    switch (Typ(r))
                    {
                    case Pt.SALT:
                        if (sim.Random.Chance(1, 50))
                        {
                            //@ DSTW + SALT -> 2xSLTW
                            sim.PartChangeType(i, x, y, Pt.SLTW);
                            // on average, convert 3 DSTW to SLTW before SALT turns into SLTW
                            if (sim.Random.Chance(1, 3))
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SLTW);
                        }
                        break;
                    case Pt.SLTW:
                        if (sim.Random.Chance(1, 2000))
                        {
                            //@ DSTW + SLTW -> 2xSLTW
                            sim.PartChangeType(i, x, y, Pt.SLTW);
                            break;
                        }
                        goto case Pt.WATR;
                    case Pt.WATR:
                        if (sim.Random.Chance(1, 100))
                        {
                            //@ DSTW + WATR -> 2xWATR
                            sim.PartChangeType(i, x, y, Pt.WATR);
                        }
                        break;
                    case Pt.RBDM:
                    case Pt.LRBD:
                        if ((sim.Legacy || parts[i].Temp > 12.0f) && sim.Random.Chance(1, 100))
                        {
                            //@ DSTW + RBDM/LRBD -> FIRE + RBDM/LRBD
                            sim.PartChangeType(i, x, y, Pt.FIRE);
                            parts[i].Life = 4;
                        }
                        break;
                    case Pt.FIRE:
                        sim.KillPart(Id(r));
                        if (sim.Random.Chance(1, 30))
                        {
                            sim.KillPart(i);
                            return true;
                        }
                        break;
                    case Pt.SMKE:
                        if (parts[Id(r)].Temp > (40 + 273.15f) && parts[Id(r)].Temp < (60 + 273.15f) &&
                            parts[i].Temp > (40 + 273.15f) && parts[i].Temp < (60 + 273.15f))
                        {
                            if (sim.Random.Chance(1, 100))
                            {
                                //@ DSTW + SMKE -> BASE
                                sim.PartChangeType(i, x, y, Pt.BASE);
                                parts[i].Life = 1;
                                sim.KillPart(Id(r));
                            }
                        }
                        break;
                    default:
                        continue;
                    }
                }
            }
        }
        return false;
    }
}
