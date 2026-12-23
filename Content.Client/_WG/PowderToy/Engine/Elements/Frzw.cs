// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FRZW.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Frzw
{
    public static PowderElement Define() => new()
    {
        Name = "FRZW",
        Colour = 0x1020C0,
        MenuVisible = false,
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
        Properties = Props.Liquid | Props.LifeDec,
        LowTemperature = 53.0f,
        LowTemperatureTransition = Pt.ICEI,
        Update = Update,
        Default =
        {
            Temp = 120.0f,
            Life = 100,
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
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.WATR && sim.Random.Chance(1, 14))
                    {
                        //@ FRZW + WATR -> 2xFRZW
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.FRZW);
                    }
                }
            }
        }
        if ((parts[i].Life == 0 && sim.Random.Chance(1, 192)) || sim.Random.Chance(100 - parts[i].Life, 50000))
        {
            //@ FRZW -> ICEI(FRZW)
            sim.PartChangeType(i, x, y, Pt.ICEI);
            parts[i].Ctype = Pt.FRZW;
            parts[i].Temp = Restrict(parts[i].Temp - 200.0f, MinTemp, MaxTemp);
        }
        return false;
    }
}
