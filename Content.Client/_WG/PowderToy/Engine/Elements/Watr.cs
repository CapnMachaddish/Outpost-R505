// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/WATR.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Watr
{
    public static PowderElement Define() => new()
    {
        Name = "WATR",
        Colour = 0x2030D0,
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
        HeatConduct = 29,
        Properties = Props.Liquid | Props.Conducts | Props.LifeDec | Props.NeutronPass | Props.PhotonPass,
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
        // Water reacts with nothing when all its neighbours are water. Skipping the search is an addition to the original.
        if (nt == surroundSpace)
            return false;

        var parts = sim.Parts;
        var pmap = sim.Map;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.SALT && sim.Random.Chance(1, 50))
                    {
                        //@ WATR + SALT -> SLTW + SALT
                        sim.PartChangeType(i, x, y, Pt.SLTW);
                        // on average, convert 3 WATR to SLTW before SALT turns into SLTW
                        if (sim.Random.Chance(1, 3))
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SLTW);
                    }
                    else if ((Typ(r) == Pt.RBDM || Typ(r) == Pt.LRBD) && (sim.Legacy || parts[i].Temp > (273.15f + 12.0f)) && sim.Random.Chance(1, 100))
                    {
                        //@ WATR + RBDM/LRBD -> FIRE + RBDM/LRBD
                        sim.PartChangeType(i, x, y, Pt.FIRE);
                        parts[i].Life = 4;
                        parts[i].Ctype = Pt.WATR;
                    }
                    else if (Typ(r) == Pt.FIRE && parts[Id(r)].Ctype != Pt.WATR)
                    {
                        sim.KillPart(Id(r));
                        if (sim.Random.Chance(1, 30))
                        {
                            sim.KillPart(i);
                            return true;
                        }
                    }
                    else if (Typ(r) == Pt.SLTW && sim.Random.Chance(1, 2000))
                    {
                        //@ WATR + SLTW -> 2xSLTW
                        sim.PartChangeType(i, x, y, Pt.SLTW);
                    }
                    else if (Typ(r) == Pt.ROCK && Math.Abs(parts[i].Vx) + Math.Abs(parts[i].Vy) >= 0.5 && sim.Random.Chance(1, 1000)) // ROCK erosion
                    {
                        //@ WATR + ROCK -> WATR + SAND/STNE
                        if (sim.Random.Chance(1, 3))
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SAND);
                        else
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.STNE);
                    }
                }
            }
        }
        return false;
    }
}
