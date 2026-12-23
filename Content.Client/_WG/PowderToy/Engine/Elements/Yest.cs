// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/YEST.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Yest
{
    public static PowderElement Define() => new()
    {
        Name = "YEST",
        Colour = 0xEEE0C0,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = 0.7f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Flammable = 15,
        Hardness = 31,
        Weight = 80,
        HeatConduct = 70,
        Properties = Props.Powder,
        HighTemperature = 373.0f,
        HighTemperatureTransition = Pt.DYST,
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
                        continue;
                    if (Typ(r) == Pt.DYST && sim.Random.Chance(1, 6) && !sim.Legacy)
                    {
                        //@ YEST -> DYST
                        sim.PartChangeType(i, x, y, Pt.DYST);
                    }
                }
            }
        }
        if (parts[i].Temp > 303 && parts[i].Temp < 317) {
            sim.CreatePart(-1, x + sim.Random.Between(-1, 1), y + sim.Random.Between(-1, 1), Pt.YEST);
        }
        return false;
    }
}
