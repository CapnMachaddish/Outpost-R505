// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/TTAN.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Ttan
{
    public static PowderElement Define() => new()
    {
        Name = "TTAN",
        Colour = 0x909090,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Meltable = 1,
        Hardness = 48,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.Conducts | Props.HotGlow | Props.LifeDec,
        HighTemperature = 1941.0f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int ttan = 0;
        if (nt <= 2)
            ttan = 2;
        else if (parts[i].Tmp != 0)
            ttan = 2;
        else if (nt <= 6)
        {
            for (int rx = -1; rx <= 1; rx++)
            {
                for (int ry = -1; ry <= 1; ry++)
                {
                    if ((rx == 0) != (ry == 0))
                    {
                        if (Typ(pmap[(y + ry) * XRes + x + rx]) == Pt.TTAN)
                            ttan++;
                    }
                }
            }
        }

        if (ttan >= 2)
        {
            sim.Air.BlockAir[y / Cell * XCells + x / Cell] = true;
            sim.Air.BlockHeat[y / Cell * XCells + x / Cell] = 0x8;
        }
        return false;
    }
}
