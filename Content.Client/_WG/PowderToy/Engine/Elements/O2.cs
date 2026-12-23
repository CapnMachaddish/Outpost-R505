// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/O2.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class O2
{
    public static PowderElement Define() => new()
    {
        Name = "OXYG",
        Colour = 0x80A0FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 2.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.1f,
        Gravity = 0.0f,
        Diffusion = 3.0f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 1,
        HeatConduct = 70,
        Properties = Props.Gas,
        LowTemperature = 90.0f,
        LowTemperatureTransition = Pt.LO2,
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

                    if (Typ(r) == Pt.FIRE)
                    {
                        parts[Id(r)].Temp += sim.Random.Between(0, 99);
                        if ((parts[Id(r)].Tmp & 0x01) != 0)
                            parts[Id(r)].Temp = 3473;
                        parts[Id(r)].Tmp |= 2;

                        //@ O2 + FIRE -> 2xFIRE
                        sim.CreatePart(i, x, y, Pt.FIRE);
                        parts[i].Temp += sim.Random.Between(0, 99);
                        parts[i].Tmp |= 2;
                    }
                    else if (Typ(r) == Pt.PLSM && (parts[Id(r)].Tmp & 4) == 0)
                    {
                        //@ O2 + PLSM -> FIRE + PLSM
                        sim.CreatePart(i, x, y, Pt.FIRE);
                        parts[i].Temp += sim.Random.Between(0, 99);
                        parts[i].Tmp |= 2;
                    }
                }
            }
        }
        if (parts[i].Temp > 9973.15 && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 250.0f)
        {
            var gravx = sim.GravityX[y / Cell * XCells + x / Cell];
            var gravy = sim.GravityY[y / Cell * XCells + x / Cell];
            //@ O2 -> BRMT + NEUT + PHOT + GRVT + sometimes PLSM
            if (gravx * gravx + gravy * gravy > 400)
            {
                if (sim.Random.Chance(1, 5))
                {
                    int j;
                    sim.CreatePart(i, x, y, Pt.BRMT);

                    j = sim.CreatePart(-3, x, y, Pt.NEUT);
                    if (j != -1)
                        parts[j].Temp = MaxTemp;
                    j = sim.CreatePart(-3, x, y, Pt.PHOT);
                    if (j != -1)
                    {
                        parts[j].Temp = MaxTemp;
                        parts[j].Tmp = 0x1;
                    }
                    int rx = x + sim.Random.Between(-1, 1), ry = y + sim.Random.Between(-1, 1), r = Typ(pmap[ry * XRes + rx]);
                    if (can_move[Pt.PLSM * ElementCount + r] != 0 || r == Pt.O2)
                    {
                        j = sim.CreatePart(-3, rx, ry, Pt.PLSM);
                        if (j > -1)
                        {
                            parts[j].Temp = MaxTemp;
                            parts[j].Tmp |= 4;
                        }
                    }
                    j = sim.CreatePart(-3, x, y, Pt.GRVT);
                    if (j != -1)
                        parts[j].Temp = MaxTemp;
                    parts[i].Temp = MaxTemp;
                    sim.Air.Pressure[y / Cell * XCells + x / Cell] = MaxPressure;
                }
            }
        }
        return false;
    }
}
