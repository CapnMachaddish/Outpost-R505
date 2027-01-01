// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BMTL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bmtl
{
    public static PowderElement Define() => new()
    {
        Name = "BMTL",
        Colour = 0x505070,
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
        Hardness = 1,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.Conducts | Props.LifeDec | Props.HotGlow,
        HighPressure = 1.0f,
        HighPressureTransition = SpecialTransition,
        HighTemperature = 1273.0f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Tmp > 1)
        {
            parts[i].Tmp--;
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if ((Typ(r) == Pt.METL || Typ(r) == Pt.IRON) && sim.Random.Chance(1, 100))
                        {
                            //@ BMTL + METL/IRON -> 2xBMTL
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.BMTL);
                            parts[Id(r)].Tmp = (parts[i].Tmp <= 7) ? parts[i].Tmp = 1 : parts[i].Tmp - sim.Random.Between(0, 4);
                        }
                    }
                }
            }
        }
        else if (parts[i].Tmp == 1 && sim.Random.Chance(1, 1000))
        {
            //@ BMTL -> BRMT
            parts[i].Tmp = 0;
            sim.PartChangeType(i, x, y, Pt.BRMT);
        }
        return false;
    }
}
