// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/RIME.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Rime
{
    public static PowderElement Define() => new()
    {
        Name = "RIME",
        Colour = 0xCCCCCC,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.00f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.00f,
        Loss = 0.00f,
        Collision = 0.00f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 32,
        Weight = 100,
        HeatConduct = 100,
        Properties = Props.Solid,
        CarriesTypeIn = 1U << FieldCtype,
        HighTemperature = 273.15f,
        HighTemperatureTransition = SpecialTransition,
        Update = Update,
        Default =
        {
            Temp = -30.0f + 273.15f,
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
                    if (Typ(r) == Pt.SPRK)
                    {
                        //@ RIME -> FOG
                        sim.PartChangeType(i, x, y, Pt.FOG);
                        parts[i].Life = sim.Random.Between(60, 119);
                    }
                    // GAS increases acidity
                    else if (Typ(r) == Pt.GAS && parts[i].Tmp < 10)
                    {
                        sim.KillPart(Id(r));
                        if (parts[i].Ctype == Pt.DSTW)
                            parts[i].Ctype = 0;
                        else
                            parts[i].Tmp++;
                    }
                    else if (Typ(r) == Pt.FOG && parts[Id(r)].Life > 0)
                    {
                        //@ RIME + FOG -> 2xFOG
                        sim.PartChangeType(i, x, y, Pt.FOG);
                        parts[i].Life = parts[Id(r)].Life;
                    }
                }
            }
        }
        return false;
    }
}
