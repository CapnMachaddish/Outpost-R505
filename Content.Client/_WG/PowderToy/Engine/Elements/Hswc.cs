// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/HSWC.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Hswc
{
    public static PowderElement Define() => new()
    {
        Name = "HSWC",
        Colour = 0x3B0A0A,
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
        HeatConduct = 251,
        Properties = Props.Solid,
        Update = Update,
        Graphics = Graphics,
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
            bool deserializeTemp = parts[i].Tmp == 1;
            for (var rx = -2; rx <= 2; rx++)
            {
                for (var ry = -2; ry <= 2; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            r = sim.Photons[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if (Typ(r) == Pt.HSWC)
                        {
                            if (parts[Id(r)].Life < 10 && parts[Id(r)].Life > 0)
                                parts[i].Life = 9;
                            else if (parts[Id(r)].Life == 0)
                                parts[Id(r)].Life = 10;
                        }
                        if (deserializeTemp && Typ(r) == Pt.FILT)
                        {
                            if (rx >= -1 && rx <= 1 && ry >= -1 && ry <= 1)
                            {
                                int newTemp = parts[Id(r)].Ctype - 0x10000000;
                                if (newTemp >= MinTemp && newTemp <= MaxTemp)
                                    parts[i].Temp = (float) (parts[Id(r)].Ctype - 0x10000000);
                            }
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
        look.Red += lifemod;
    }
}
