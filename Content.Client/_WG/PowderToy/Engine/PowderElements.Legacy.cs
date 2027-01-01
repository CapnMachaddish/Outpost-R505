// Ported from The Powder Toy (GPL-3.0), src/simulation/Element.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

public static partial class PowderElements
{
    /// <summary>Rules that stand in for heat when it is turned off.</summary>
    public static void LegacyUpdate(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int r, rx, ry;
        int t = parts[i].Type;
        if (t == Pt.WTRV) {
            for (rx = -2; rx < 3; rx++)
                for (ry = -2; ry < 3; ry++)
                    if (x + rx >= 0 && y + ry > 0 &&
                            x + rx < XRes && y + ry < YRes && (rx != 0 || ry != 0))
                    {
                        r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if ((Typ(r) == Pt.WATR || Typ(r) == Pt.DSTW || Typ(r) == Pt.SLTW) && sim.Random.Chance(1, 1000))
                        {
                            sim.PartChangeType(i, x, y, Pt.WATR);
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.WATR);
                        }
                        if ((Typ(r) == Pt.ICEI || Typ(r) == Pt.SNOW) && sim.Random.Chance(1, 1000))
                        {
                            sim.PartChangeType(i, x, y, Pt.WATR);
                            if (sim.Random.Chance(1, 1000))
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.WATR);
                        }
                    }
        }
        else if (t == Pt.WATR) {
            for (rx = -2; rx < 3; rx++)
                for (ry = -2; ry < 3; ry++)
                    if (x + rx >= 0 && y + ry > 0 &&
                            x + rx < XRes && y + ry < YRes && (rx != 0 || ry != 0))
                    {
                        r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if ((Typ(r) == Pt.FIRE || Typ(r) == Pt.LAVA) && sim.Random.Chance(1, 10))
                        {
                            sim.PartChangeType(i, x, y, Pt.WTRV);
                        }
                    }
        }
        else if (t == Pt.SLTW) {
            for (rx = -2; rx < 3; rx++)
                for (ry = -2; ry < 3; ry++)
                    if (x + rx >= 0 && y + ry > 0 &&
                            x + rx < XRes && y + ry < YRes && (rx != 0 || ry != 0))
                    {
                        r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if ((Typ(r) == Pt.FIRE || Typ(r) == Pt.LAVA) && sim.Random.Chance(1, 10))
                        {
                            if (sim.Random.Chance(1, 4))
                                sim.PartChangeType(i, x, y, Pt.SALT);
                            else
                                sim.PartChangeType(i, x, y, Pt.WTRV);
                        }
                    }
        }
        else if (t == Pt.DSTW) {
            for (rx = -2; rx < 3; rx++)
                for (ry = -2; ry < 3; ry++)
                    if (x + rx >= 0 && y + ry > 0 &&
                            x + rx < XRes && y + ry < YRes && (rx != 0 || ry != 0))
                    {
                        r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if ((Typ(r) == Pt.FIRE || Typ(r) == Pt.LAVA) && sim.Random.Chance(1, 10))
                        {
                            sim.PartChangeType(i, x, y, Pt.WTRV);
                        }
                    }
        }
        else if (t == Pt.ICEI) {
            for (rx = -2; rx < 3; rx++)
                for (ry = -2; ry < 3; ry++)
                    if (x + rx >= 0 && y + ry > 0 && x + rx < XRes && y + ry < YRes && (rx != 0 || ry != 0))
                    {
                        r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if ((Typ(r) == Pt.WATR || Typ(r) == Pt.DSTW) && sim.Random.Chance(1, 1000))
                        {
                            sim.PartChangeType(i, x, y, Pt.ICEI);
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.ICEI);
                        }
                    }
        }
        else if (t == Pt.SNOW) {
            for (rx = -2; rx < 3; rx++)
                for (ry = -2; ry < 3; ry++)
                    if (x + rx >= 0 && y + ry > 0 && x + rx < XRes && y + ry < YRes && (rx != 0 || ry != 0))
                    {
                        r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if ((Typ(r) == Pt.WATR || Typ(r) == Pt.DSTW) && sim.Random.Chance(1, 1000))
                        {
                            sim.PartChangeType(i, x, y, Pt.ICEI);
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.ICEI);
                        }
                        if ((Typ(r) == Pt.WATR || Typ(r) == Pt.DSTW) && sim.Random.Chance(3, 200))
                            sim.PartChangeType(i, x, y, Pt.WATR);
                    }
        }
        if (t == Pt.WTRV && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 4.0f)
            sim.PartChangeType(i, x, y, Pt.DSTW);
        if (t == Pt.OIL && sim.Air.Pressure[y / Cell * XCells + x / Cell] < -6.0f)
            sim.PartChangeType(i, x, y, Pt.GAS);
        if (t == Pt.GAS && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 6.0f)
            sim.PartChangeType(i, x, y, Pt.OIL);
        if (t == Pt.DESL && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 12.0f)
        {
            sim.PartChangeType(i, x, y, Pt.FIRE);
            parts[i].Life = sim.Random.Between(120, 169);
        }
    }
}
