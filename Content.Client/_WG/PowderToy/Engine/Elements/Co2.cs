// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/CO2.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Co2
{
    public static PowderElement Define() => new()
    {
        Name = "CO2",
        Colour = 0x666666,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 2.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.1f,
        Gravity = 0.1f,
        Diffusion = 1.0f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 0,
        Weight = 1,
        HeatConduct = 88,
        Properties = Props.Gas,
        LowTemperature = 194.65f,
        LowTemperatureTransition = Pt.DRIC,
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
                    if (r == 0)
                    {
                        if (parts[i].Ctype == 5 && sim.Random.Chance(1, 2000))
                        {
                            //@ CO2 -> WATR
                            if (sim.CreatePart(-1, x + rx, y + ry, Pt.WATR) >= 0)
                                parts[i].Ctype = 0;
                        }
                        continue;
                    }
                    if (Typ(r) == Pt.FIRE)
                    {
                        sim.KillPart(Id(r));
                        if (sim.Random.Chance(1, 30))
                        {
                            sim.KillPart(i);
                            return true;
                        }
                    }
                    else if ((Typ(r) == Pt.WATR || Typ(r) == Pt.DSTW) && sim.Random.Chance(1, 50))
                    {
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.CBNW);
                        if (parts[i].Ctype == 5) //conserve number of water particles - ctype=5 means this CO2 hasn't released the water particle from BUBW yet
                        {
                            //@ CO2 + WATR/DSTW -> WATR + CBNW
                            sim.CreatePart(i, x, y, Pt.WATR);
                            return false;
                        }
                        else
                        {
                            //@ CO2 + WATR/DSTW -> CBNW
                            sim.KillPart(i);
                            return true;
                        }
                    }
                }
            }
        }
        if (parts[i].Temp > 9773.15 && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 200.0f)
        {
            if (sim.Random.Chance(1, 5))
            {
                int j;
                //@ CO2 -> O2 + NEUT
                sim.CreatePart(i, x, y, Pt.O2);
                j = sim.CreatePart(-3, x, y, Pt.NEUT);
                if (j != -1)
                    parts[j].Temp = MaxTemp;
                if (sim.Random.Chance(1, 50))
                {
                    //@ CO2 -> O2 + NEUT + ELEC
                    j = sim.CreatePart(-3, x, y, Pt.ELEC);
                    if (j != -1)
                        parts[j].Temp = MaxTemp;
                }
                parts[i].Temp = MaxTemp;
                sim.Air.Pressure[y / Cell * XCells + x / Cell] += 100;
            }
        }
        return false;
    }
}
