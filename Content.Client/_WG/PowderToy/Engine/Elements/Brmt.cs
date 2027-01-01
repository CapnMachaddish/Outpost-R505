// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BRMT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Brmt
{
    public static PowderElement Define() => new()
    {
        Name = "BRMT",
        Colour = 0x705060,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = 0.4f,
        AirDrag = 0.04f * Cfds,
        AirLoss = 0.94f,
        Loss = 0.95f,
        Collision = -0.1f,
        Gravity = 0.3f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Meltable = 2,
        Hardness = 2,
        Weight = 90,
        HeatConduct = 211,
        Properties = Props.Powder | Props.Conducts | Props.LifeDec | Props.HotGlow,
        CarriesTypeIn = 1U << FieldCtype,
        HighTemperature = 1273.0f,
        HighTemperatureTransition = SpecialTransition,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Temp > 523.15f)//250.0f+273.15f
        {
            var tempFactor = (int) (1000 - ((523.15f - parts[i].Temp) * 2));
            if (tempFactor < 2)
                tempFactor = 2;
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if (Typ(r) == Pt.BREC && sim.Random.Chance(1, (uint) tempFactor))
                        {
                            if (sim.Random.Chance(1, 2))
                            {
                                //@ BRMT + BREC -> BRMT + THRM
                                sim.CreatePart(Id(r), x + rx, y + ry, Pt.THRM);
                            }
                            else //@ BRMT + BREC -> THRM + BREC
                                sim.CreatePart(i, x, y, Pt.THRM);
                        }
                    }
                }
            }
        }
        return false;
    }
}
