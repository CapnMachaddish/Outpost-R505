// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BREC.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Brec
{
    public static PowderElement Define() => new()
    {
        Name = "BREL",
        Colour = 0x707060,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = 0.4f,
        AirDrag = 0.04f * Cfds,
        AirLoss = 0.94f,
        Loss = 0.95f,
        Collision = -0.1f,
        Gravity = 0.18f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Meltable = 2,
        Hardness = 2,
        Weight = 90,
        HeatConduct = 211,
        Properties = Props.Powder | Props.Conducts | Props.LifeDec | Props.HotGlow,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        if (parts[i].Life != 0)
        {
            if (sim.Air.Pressure[y / Cell * XCells + x / Cell] > 10.0f)
            {
                if (parts[i].Temp > 9000 && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 30.0f && sim.Random.Chance(1, 200))
                {
                    //@ BREC -> EXOT
                    sim.PartChangeType(i, x, y, Pt.EXOT);
                    parts[i].Life = 1000;
                }
                parts[i].Temp += sim.Air.Pressure[y / Cell * XCells + x / Cell] / 8;
            }
        }
        return false;
    }
}
