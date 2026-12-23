// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/CAUS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Caus
{
    public static PowderElement Define() => new()
    {
        Name = "CAUS",
        Colour = 0x80FFA0,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 2.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.1f,
        Gravity = 0.0f,
        Diffusion = 1.50f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 1,
        HeatConduct = 70,
        Properties = Props.Gas | Props.Deadly,
        Update = Update,
        Default =
        {
            Life = 75,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        bool converted = false;
        for (int rx = -2; rx <= 2; rx++)
        {
            for (int ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.GAS)
                    {
                        if (sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell] > 3)
                        {
                            //@ CAUS + GAS -> 2xRFRG
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.RFRG);
                            sim.PartChangeType(i, x, y, Pt.RFRG);
                            converted = true;
                        }
                    }
                    else if (Typ(r) != Pt.ACID && Typ(r) != Pt.CAUS && Typ(r) != Pt.RFRG && Typ(r) != Pt.RFGL)
                    {
                        if ((Typ(r) != Pt.CLNE && Typ(r) != Pt.PCLN && ((Typ(r) != Pt.FOG && Typ(r) != Pt.RIME) || parts[Id(r)].Tmp <= 5) && sim.Random.Chance(elements[Typ(r)].Hardness, 1000)) && parts[i].Life > 50)
                        {
                            // GLAS protects stuff from acid
                            if (sim.PartsAvg(i, Id(r), Pt.GLAS) != Pt.GLAS)
                            {
                                float newtemp = (60.0f - (float) elements[Typ(r)].Hardness) * 7.0f;
                                if (newtemp < 0)
                                    newtemp = 0;
                                parts[i].Temp += newtemp;
                                parts[i].Life--;
                                sim.KillPart(Id(r));
                            }
                        }
                        else if (parts[i].Life <= 50)
                        {
                            sim.KillPart(i);
                            return true;
                        }
                    }
                }
            }
        }
        return converted;
    }
}
