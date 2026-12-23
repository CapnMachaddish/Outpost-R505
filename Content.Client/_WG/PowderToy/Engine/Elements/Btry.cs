// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BTRY.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Btry
{
    public static PowderElement Define() => new()
    {
        Name = "BTRY",
        Colour = 0x858505,
        MenuVisible = true,
        MenuSection = PowderMenu.Elec,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid,
        HighTemperature = 2273.0f,
        HighTemperatureTransition = Pt.PLSM,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if ((rx != 0 || ry != 0) && Abs(rx) + Abs(ry) < 4)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    var rt = Typ(r);
                    var pavg = sim.PartsAvg(i, Id(r), Pt.INSL);
                    if (pavg != Pt.INSL && pavg != Pt.RSSS)
                    {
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
        return false;
    }
}
