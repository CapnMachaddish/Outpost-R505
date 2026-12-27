// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/WARP.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Warp
{
    public static PowderElement Define() => new()
    {
        Name = "WARP",
        Colour = 0x101010,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.8f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.9f,
        Loss = 0.70f,
        Collision = -0.1f,
        Gravity = 0.0f,
        Diffusion = 3.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 30,
        Weight = 1,
        HeatConduct = 100,
        Properties = Props.Gas | Props.LifeDec | Props.LifeKill,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Tmp2 > 2000)
        {
            parts[i].Temp = 10000;
            sim.Air.Pressure[y / Cell * XCells + x / Cell] = Restrict(sim.Air.Pressure[y / Cell * XCells + x / Cell] + (parts[i].Tmp2 / 5000) * Cfds, MinPressure, MaxPressure);
            //@ WARP -> WARP + ELEC
            if (sim.Random.Chance(1, 50))
                sim.CreatePart(-3, x, y, Pt.ELEC);
        }
        for (int trade = 0; trade < 5; trade++)
        {
            int rx = sim.Random.Between(-1, 1);
            int ry = sim.Random.Between(-1, 1);
            if (rx != 0 || ry != 0)
            {
                int r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0)
                    continue;
                if (Typ(r) != Pt.WARP && Typ(r) != Pt.STKM && Typ(r) != Pt.STKM2 && Typ(r) != Pt.DMND && Typ(r) != Pt.CLNE && Typ(r) != Pt.BCLN && Typ(r) != Pt.PCLN)
                {
                    parts[i].X = parts[Id(r)].X;
                    parts[i].Y = parts[Id(r)].Y;
                    parts[Id(r)].X = (float) x;
                    parts[Id(r)].Y = (float) y;
                    parts[Id(r)].Vx = sim.Random.Between(-2, 1) + 0.5f;
                    parts[Id(r)].Vy = (float) sim.Random.Between(-2, 1);
                    parts[i].Life += 4;
                    sim.SetMap(x, y, r);
                    sim.SetMap(x + rx, y + ry, MapEntry(i, parts[i].Type));
                    trade = 5;
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.Red = look.Green = look.Blue = look.Alpha = 0;
        look.Mode |= PixelMode.NoDecoration;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Life = sim.Random.Between(70, 164);
    }
}
