// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FRZZ.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Frzz
{
    public static PowderElement Define() => new()
    {
        Name = "FRZZ",
        Colour = 0xC0E0FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = 0.7f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.90f,
        Collision = -0.1f,
        Gravity = 0.05f,
        Diffusion = 0.01f,
        HotAir = -0.00005f * Cfds,
        Falldown = 1,
        Hardness = 20,
        Weight = 50,
        HeatConduct = 46,
        Properties = Props.Powder,
        HighPressure = 1.8f,
        HighPressureTransition = Pt.SNOW,
        LowTemperature = 50.0f,
        LowTemperatureTransition = Pt.ICEI,
        HighTemperature = 273.15f,
        HighTemperatureTransition = Pt.FRZW,
        Update = Update,
        Default =
        {
            Temp = 253.15f,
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
                    if (Typ(r) == Pt.WATR && sim.Random.Chance(1, 20))
                    {
                        //@ FRZZ + WATR -> FRZW
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.FRZW);
                        parts[Id(r)].Life = 100;
                        sim.KillPart(i);
                        return true;
                    }
                }
            }
        }
        return false;
    }
}
