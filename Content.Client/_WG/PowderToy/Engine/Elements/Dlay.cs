// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/DLAY.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Dlay
{
    public static PowderElement Define() => new()
    {
        Name = "DLAY",
        Colour = 0x753590,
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
            Temp = 4.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var oldl = parts[i].Life;
        if (parts[i].Life > 0)
            parts[i].Life--;
        if (parts[i].Temp <= 1.0f + 273.15f)
            parts[i].Temp = 1.0f + 273.15f;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    var pavg = sim.PartsAvg(Id(r), i, Pt.INSL);
                    if (pavg == Pt.INSL || pavg == Pt.RSSS)
                        continue;

                    if (Typ(r) == Pt.SPRK && parts[i].Life == 0 && parts[Id(r)].Life > 0 && parts[Id(r)].Life < 4 && parts[Id(r)].Ctype == Pt.PSCN)
                    {
                        parts[i].Life = (int) (parts[i].Temp - 273.15f + 0.5f);
                    }
                    else if (Typ(r) == Pt.DLAY)
                    {
                        if (parts[i].Life == 0)
                        {
                            if (parts[Id(r)].Life != 0)
                            {
                                parts[i].Life = parts[Id(r)].Life;
                                if (Id(r) > i) //If the other particle hasn't been life updated
                                    parts[i].Life--;
                            }
                        }
                        else if (parts[Id(r)].Life == 0)
                        {
                            parts[Id(r)].Life = parts[i].Life;
                            if (Id(r) > i) //If the other particle hasn't been life updated
                                parts[Id(r)].Life++;
                        }
                    }
                    else if (Typ(r) == Pt.NSCN && oldl == 1)
                    {
                        sim.CreatePart(-1, x + rx, y + ry, Pt.SPRK);
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int stage = (int) (((float) cpart.Life / (cpart.Temp - 273.15)) * 100.0f);
        look.Red += stage;
        look.Green += stage;
        look.Blue += stage;
    }
}
