// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/NBLE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Nble
{
    public static PowderElement Define() => new()
    {
        Name = "NBLE",
        Colour = 0xEB4917,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 1.0f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.1f,
        Gravity = 0.0f,
        Diffusion = 0.75f,
        HotAir = 0.001f * Cfds,
        Hardness = 1,
        PhotonReflectWavelengths = 0x3FFF8000,
        Weight = 1,
        HeatConduct = 106,
        Properties = Props.Gas | Props.Conducts | Props.LifeDec,
        Update = Update,
        Default =
        {
            Temp = RoomTemp + 2.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var can_move = sim.CanMove;
        if (parts[i].Temp > 5273.15 && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 100.0f)
        {
            parts[i].Tmp |= 0x1;
            //@ NBLE -> CO2 + NEUT + PHOT + sometimes ELEC + PLSM
            if (sim.Random.Chance(1, 5))
            {
                int j;
                float temp = parts[i].Temp;
                sim.CreatePart(i, x, y, Pt.CO2);

                j = sim.CreatePart(-3, x, y, Pt.NEUT);
                if (j != -1)
                    parts[j].Temp = temp;
                if (sim.Random.Chance(1, 25))
                {
                    j = sim.CreatePart(-3, x, y, Pt.ELEC);
                    if (j != -1)
                        parts[j].Temp = temp;
                }
                j = sim.CreatePart(-3, x, y, Pt.PHOT);
                if (j != -1)
                {
                    parts[j].Ctype = 0xF800000;
                    parts[j].Temp = temp;
                    parts[j].Tmp = 0x1;
                }
                int rx = x + sim.Random.Between(-1, 1), ry = y + sim.Random.Between(-1, 1), rt = Typ(pmap[ry * XRes + rx]);
                if (can_move[Pt.PLSM * ElementCount + rt] != 0 || rt == Pt.NBLE)
                {
                    j = sim.CreatePart(-3, rx, ry, Pt.PLSM);
                    if (j != -1)
                    {
                        parts[j].Temp = temp;
                        parts[j].Tmp |= 4;
                    }
                }
                parts[i].Temp = temp + 1750 + sim.Random.Between(0, 499);
                sim.Air.Pressure[y / Cell * XCells + x / Cell] += 50;
            }
        }
        return false;
    }
}
