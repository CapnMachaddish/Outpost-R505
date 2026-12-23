// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/CLST.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Clst
{
    public static PowderElement Define() => new()
    {
        Name = "CLST",
        Colour = 0xE4A4A4,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = 0.7f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.94f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.2f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Meltable = 2,
        Hardness = 2,
        Weight = 55,
        HeatConduct = 70,
        Properties = Props.Powder,
        HighTemperature = 1256.0f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.WATR)
                    {
                        if (sim.Random.Chance(1, 1500))
                        {
                            //@ CLST + WATR -> PSTS
                            sim.CreatePart(i, x, y, Pt.PSTS);
                            sim.KillPart(Id(r));
                        }
                    }
                    else if (Typ(r) == Pt.NITR)
                    {
                        //@ CLST + NITR -> 2xBANG
                        sim.CreatePart(i, x, y, Pt.BANG);
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.BANG);
                    }
                    else if (Typ(r) == Pt.CLST)
                    {
                        float cxy;
                        if (parts[i].Temp < 195)
                            cxy = 0.05f;
                        else if (parts[i].Temp < 295)
                            cxy = 0.015f;
                        else if (parts[i].Temp < 350)
                            cxy = 0.01f;
                        else
                            cxy = 0.005f;
                        parts[i].Vx += cxy * rx;
                        parts[i].Vy += cxy * ry;//These two can be set not to calculate over 350 later. They do virtually nothing over 0.005.
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int z = (cpart.Tmp - 5) * 16;//speckles!
        look.Red += z;
        look.Green += z;
        look.Blue += z;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Tmp = sim.Random.Between(0, 6);
    }
}
