// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/H2.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class H2
{
    public static PowderElement Define() => new()
    {
        Name = "HYGN",
        Colour = 0x5070FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 2.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.10f,
        Gravity = 0.00f,
        Diffusion = 3.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 1,
        HeatConduct = 251,
        Properties = Props.Gas | Props.PhotonPass,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var can_move = sim.CanMove;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    var rt = Typ(r);
                    if (sim.Air.Pressure[y / Cell * XCells + x / Cell] > 8.0f && rt == Pt.DESL)
                    {
                        //@ H2 + DESL -> OIL + WATR
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.WATR);
                        sim.PartChangeType(i, x, y, Pt.OIL);
                        return true;
                    }
                    if (sim.Air.Pressure[y / Cell * XCells + x / Cell] > 45.0f)
                    {
                        if (parts[Id(r)].Temp > 2273.15)
                            continue;
                    }
                    else
                    {
                        if (rt == Pt.FIRE)
                        {
                            if ((parts[Id(r)].Tmp & 0x02) != 0)
                                parts[Id(r)].Temp = 3473.0f;
                            else
                                parts[Id(r)].Temp = 2473.15f;
                            parts[Id(r)].Tmp |= 1;
                            //@ H2 + FIRE -> 2xFIRE
                            sim.CreatePart(i, x, y, Pt.FIRE);
                            parts[i].Temp += sim.Random.Between(0, 99);
                            parts[i].Tmp |= 1;
                            return true;
                        }
                        else if ((rt == Pt.PLSM && (parts[Id(r)].Tmp & 4) == 0) || (rt == Pt.LAVA && parts[Id(r)].Ctype != Pt.BMTL))
                        {
                            //@ H2 + PLSM/LAVA -> FIRE + PLSM/LAVA
                            sim.CreatePart(i, x, y, Pt.FIRE);
                            parts[i].Temp += sim.Random.Between(0, 99);
                            parts[i].Tmp |= 1;
                            return true;
                        }
                    }
                }
            }
        }
        if (parts[i].Temp > 2273.15 && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 50.0f)
        {
            if (sim.Random.Chance(1, 5))
            {
                int j;
                float temp = parts[i].Temp;
                sim.CreatePart(i, x, y, Pt.NBLE);
                parts[i].Tmp = 0x1;

                //@ H2 -> NBLE + NEUT + PHOT
                j = sim.CreatePart(-3, x, y, Pt.NEUT);
                if (j > -1)
                    parts[j].Temp = temp;
                if (sim.Random.Chance(1, 10))
                {
                    //@ H2 -> NBLE + NEUT + PHOT + ELEC
                    j = sim.CreatePart(-3, x, y, Pt.ELEC);
                    if (j > -1)
                        parts[j].Temp = temp;
                }
                j = sim.CreatePart(-3, x, y, Pt.PHOT);
                if (j > -1)
                {
                    parts[j].Ctype = 0x7C0000;
                    parts[j].Temp = temp;
                    parts[j].Tmp = 0x1;
                }
                int rx = x + sim.Random.Between(-1, 1), ry = y + sim.Random.Between(-1, 1), rt = Typ(pmap[ry * XRes + rx]);
                if (can_move[Pt.PLSM * ElementCount + rt] != 0 || rt == Pt.H2)
                {
                    //@ H2 -> NBLE + NEUT + PHOT + ELEC + PLSM
                    j = sim.CreatePart(-3, rx, ry, Pt.PLSM);
                    if (j > -1)
                    {
                        parts[j].Temp = temp;
                        parts[j].Tmp |= 4;
                    }
                }
                parts[i].Temp = temp + sim.Random.Between(750, 1249);
                sim.Air.Pressure[y / Cell * XCells + x / Cell] += 30;
                return true;
            }
        }
        return false;
    }
}
