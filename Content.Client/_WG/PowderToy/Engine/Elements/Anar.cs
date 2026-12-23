// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/ANAR.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Anar
{
    public static PowderElement Define() => new()
    {
        Name = "ANAR",
        Colour = 0xFFFFEE,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = -0.7f,
        AirDrag = -0.02f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.80f,
        Collision = 0.1f,
        Gravity = -0.1f,
        NewtonianGravity = -1.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 29,
        Weight = 85,
        HeatConduct = 70,
        Properties = Props.Powder,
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
                    if (Typ(r) == Pt.CFLM && sim.Random.Chance(1, 4))
                    {
                        //@ ANAR + CFLM -> 2xCFLM
                        sim.PartChangeType(i, x, y, Pt.CFLM);
                        parts[i].Life = sim.Random.Between(50, 199);
                        parts[Id(r)].Temp = parts[i].Temp = 0;
                        sim.Air.Pressure[y / Cell * XCells + x / Cell] = (float) (sim.Air.Pressure[y / Cell * XCells + x / Cell] - 0.5);
                    }
                }
            }
        }
        return false;
    }
}
