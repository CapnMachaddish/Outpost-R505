// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PUMP.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Pump
{
    public static PowderElement Define() => new()
    {
        Name = "PUMP",
        Colour = 0x0A0A3B,
        MenuVisible = true,
        MenuSection = PowderMenu.Powered,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 9,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = 273.15f,
            Life = 10,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Life != 10)
        {
            if (parts[i].Life > 0)
                parts[i].Life--;
        }
        else
        {
            if (parts[i].Temp >= MaxPressure + 273.15f)
                parts[i].Temp = MaxPressure + 273.15f;
            if (parts[i].Temp <= MinPressure + 273.15f)
                parts[i].Temp = MinPressure + 273.15f;

            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (parts[i].Tmp != 1)
                    {
                        if (!(rx != 0 && ry != 0))
                            sim.Air.Pressure[((y / Cell) + ry) * XCells + (x / Cell) + rx] = (float) (sim.Air.Pressure[((y / Cell) + ry) * XCells + (x / Cell) + rx] + (0.1f * ((parts[i].Temp - 273.15) - sim.Air.Pressure[((y / Cell) + ry) * XCells + (x / Cell) + rx])));
                    }
                    else
                    {
                        int r = pmap[(y + ry) * XRes + x + rx];
                        if (Typ(r) == Pt.FILT)
                        {
                            int newPressure = parts[Id(r)].Ctype - 0x10000000;
                            if (newPressure >= 0 && newPressure <= MaxPressure - MinPressure)
                            {
                                sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell] = (float) newPressure + MinPressure;
                            }
                        }
                    }
                }
            }
            for (var rx = -2; rx <= 2; rx++)
            {
                for (var ry = -2; ry <= 2; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if (Typ(r) == Pt.PUMP)
                        {
                            if (parts[Id(r)].Life < 10 && parts[Id(r)].Life > 0)
                                parts[i].Life = 9;
                            else if (parts[Id(r)].Life == 0)
                                parts[Id(r)].Life = 10;
                        }
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int lifemod = (cpart.Life > 10 ? 10 : cpart.Life) * 19;
        look.Blue += lifemod;
    }
}
