// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GPMP.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Gpmp
{
    public static PowderElement Define() => new()
    {
        Name = "GPMP",
        Colour = 0x0A3B3B,
        MenuVisible = true,
        MenuSection = PowderMenu.Powered,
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
        HeatConduct = 0,
        Properties = Props.Solid,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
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
            if (parts[i].Temp >= 256.0f + 273.15f)
                parts[i].Temp = 256.0f + 273.15f;
            if (parts[i].Temp <= -256.0f + 273.15f)
                parts[i].Temp = -256.0f + 273.15f;

            sim.GravityMass[y / Cell * XCells + x / Cell] = (float) (0.2f * (parts[i].Temp - 273.15));
            for (var rx = -2; rx <= 2; rx++)
            {
                for (var ry = -2; ry <= 2; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if (Typ(r) == Pt.GPMP)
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
        look.Green += lifemod;
        look.Blue += lifemod;
    }
}
