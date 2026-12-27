// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/HEAC.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Heac
{
    public static PowderElement Define() => new()
    {
        Name = "HEAC",
        Colour = 0xCB6351,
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
        Hardness = 0,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid,
        HighTemperature = 1887.15f,
        Update = Update,
    };

    // Whether anything on the line insulates heat.
    public static bool CheckLine(PowderSimulation sim, int x1, int y1, int x2, int y2)
    {
        bool reverseXY = Abs(y2 - y1) > Abs(x2 - x1);
        int x, y, dx, dy, sy;
        float e, de;
        if (reverseXY)
        {
            y = x1;
            x1 = y1;
            y1 = y;
            y = x2;
            x2 = y2;
            y2 = y;
        }
        if (x1 > x2)
        {
            y = x1;
            x1 = x2;
            x2 = y;
            y = y1;
            y1 = y2;
            y2 = y;
        }
        dx = x2 - x1;
        dy = Abs(y2 - y1);
        e = 0.0f;
        if (dx != 0)
            de = dy / (float) dx;
        else
            de = 0.0f;
        y = y1;
        sy = (y1 < y2) ? 1 : -1;
        for (x = x1; x <= x2; x++)
        {
            if (reverseXY)
            {
                if (Insulates(sim, sim.Map[x * XRes + y])) return true;
            }
            else
            {
                if (Insulates(sim, sim.Map[y * XRes + x])) return true;
            }
            e += de;
            if (e >= 0.5f)
            {
                y += sy;
                if ((y1 < y2) ? (y <= y2) : (y >= y2))
                {
                    if (reverseXY)
                    {
                        if (Insulates(sim, sim.Map[x * XRes + y])) return true;
                    }
                    else
                    {
                        if (Insulates(sim, sim.Map[y * XRes + x])) return true;
                    }
                }
                e -= 1.0f;
            }
        }
        return false;
    }

    public static bool Insulates(PowderSimulation sim, int r)
    {
        return r != 0 && sim.IsHeatInsulator(sim.Parts[Id(r)]);
    }

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        const int rad = 4;
        int rry, rrx, r;
        var c_heat = 0.0f;
        var hc_total = 0.0f;

        for (int rx = -1; rx <= 1; rx++)
        {
            for (int ry = -1; ry <= 1; ry++)
            {
                rry = ry * rad;
                rrx = rx * rad;
                if (x + rrx >= 0 && x + rrx < XRes && y + rry >= 0 && y + rry < YRes && !CheckLine(sim, x, y, x + rrx, y + rry))
                {
                    r = pmap[(y + rry) * XRes + x + rrx];
                    if (r != 0 && !sim.IsHeatInsulator(parts[Id(r)]))
                    {
                        float hc = sim.HeatCapacityOf(parts[Id(r)]);
                        c_heat += parts[Id(r)].Temp * hc;
                        hc_total += hc;
                    }

                    r = sim.Photons[(y + rry) * XRes + x + rrx];
                    if (r != 0 && !sim.IsHeatInsulator(parts[Id(r)]))
                    {
                        float hc = sim.HeatCapacityOf(parts[Id(r)]);
                        c_heat += parts[Id(r)].Temp * hc;
                        hc_total += hc;
                    }
                }
            }
        }

        if (hc_total > 0.0f)
        {
            var pt = Restrict(c_heat / hc_total, MinTemp, MaxTemp);
            parts[i].Temp = pt;

            for (int rx = -1; rx <= 1; rx++)
            {
                for (int ry = -1; ry <= 1; ry++)
                {
                    rry = ry * rad;
                    rrx = rx * rad;
                    if (x + rrx >= 0 && x + rrx < XRes && y + rry >= 0 && y + rry < YRes && !CheckLine(sim, x, y, x + rrx, y + rry))
                    {
                        r = pmap[(y + rry) * XRes + x + rrx];
                        if (r != 0 && !sim.IsHeatInsulator(parts[Id(r)]))
                            parts[Id(r)].Temp = pt;

                        r = sim.Photons[(y + rry) * XRes + x + rrx];
                        if (r != 0 && !sim.IsHeatInsulator(parts[Id(r)]))
                            parts[Id(r)].Temp = pt;
                    }
                }
            }
        }

        return false;
    }
}
