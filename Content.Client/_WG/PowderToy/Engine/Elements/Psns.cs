// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PSNS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Psns
{
    public static PowderElement Define() => new()
    {
        Name = "PSNS",
        Colour = 0xDB2020,
        MenuVisible = true,
        MenuSection = PowderMenu.Sensor,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid,
        Update = Update,
        Default =
        {
            Temp = 4.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        if ((parts[i].Tmp == 0 && sim.Air.Pressure[y / Cell * XCells + x / Cell] > parts[i].Temp - 273.15f) || (parts[i].Tmp == 2 && sim.Air.Pressure[y / Cell * XCells + x / Cell] < parts[i].Temp - 273.15f))
        {
            for (var rx = -2; rx <= 2; rx++)
            {
                for (var ry = -2; ry <= 2; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        var pavg = sim.PartsAvg(i, Id(r), Pt.INSL);
                        if (pavg != Pt.INSL && pavg != Pt.RSSS)
                        {
                            var rt = Typ(r);
                            if ((elements[rt].Properties & Props.Conducts) != 0 && !(rt == Pt.WATR || rt == Pt.SLTW || rt == Pt.NTCT || rt == Pt.PTCT || rt == Pt.INWR) && parts[Id(r)].Life == 0)
                            {
                                parts[Id(r)].Life = 4;
                                parts[Id(r)].Ctype = rt;
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SPRK);
                            }
                        }
                    }
                }
            }
        }
        if (parts[i].Tmp == 1)
        {
            bool setFilt = true;
            float photonWl = sim.Air.Pressure[y / Cell * XCells + x / Cell];
            if (setFilt)
            {
                for (var rx = -1; rx <= 1; rx++)
                {
                    for (var ry = -1; ry <= 1; ry++)
                    {
                        if (rx != 0 || ry != 0)
                        {
                            var r = pmap[(y + ry) * XRes + x + rx];
                            if (r == 0)
                                continue;
                            var nx = x + rx;
                            var ny = y + ry;
                            while (Typ(r) == Pt.FILT)
                            {
                                parts[Id(r)].Ctype = 0x10000000 + (int) (RoundDouble(photonWl) - MinPressure);
                                nx += rx;
                                ny += ry;
                                if (nx < 0 || ny < 0 || nx >= XRes || ny >= YRes)
                                    break;
                                r = pmap[ny * XRes + nx];
                            }
                        }
                    }
                }
            }
        }
        return false;
    }
}
