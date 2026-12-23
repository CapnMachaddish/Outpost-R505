// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SLTW.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Sltw
{
    public static PowderElement Define() => new()
    {
        Name = "SLTW",
        Colour = 0x4050F0,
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
        Weight = 35,
        HeatConduct = 75,
        Properties = Props.Liquid | Props.Conducts | Props.LifeDec | Props.NeutronPenetrate | Props.PhotonPass,
        LowTemperature = 252.05f,
        LowTemperatureTransition = Pt.ICEI,
        HighTemperature = 383.0f,
        HighTemperatureTransition = SpecialTransition,
        Update = Update,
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
                        //@ SLTW + SALT -> 2xSLTW
                        if (sim.Random.Chance(1, 2000))
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SLTW);
                        break;
                    case Pt.PLNT:
                        if (sim.Random.Chance(1, 40))
                            sim.KillPart(Id(r));
                        break;
                    case Pt.RBDM:
                    case Pt.LRBD:
                        //@ SLTW + RBDM/LRBD -> FIRE + RBDM/LRBD
                        if ((sim.Legacy || parts[i].Temp > (273.15f + 12.0f)) && sim.Random.Chance(1, 100))
                        {
                            sim.PartChangeType(i, x, y, Pt.FIRE);
                            parts[i].Life = 4;
                            parts[i].Ctype = Pt.WATR;
                        }
                        break;
                    case Pt.FIRE:
                        if (parts[Id(r)].Ctype != Pt.WATR)
                        {
                            sim.KillPart(Id(r));
                            if (sim.Random.Chance(1, 30))
                            {
                                sim.KillPart(i);
                                return true;
                            }
                        }
                        break;
                    case Pt.NONE:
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
