// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/DEST.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Dest
{
    public static PowderElement Define() => new()
    {
        Name = "DEST",
        Colour = 0xFF3311,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = -0.05f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.95f,
        Collision = -0.1f,
        Gravity = 0.4f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 0,
        Weight = 101,
        HeatConduct = 150,
        Properties = Props.Powder | Props.LifeDec | Props.LifeKillDec,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int rx = sim.Random.Between(-2, 2);
        int ry = sim.Random.Between(-2, 2);
        int r = pmap[(y + ry) * XRes + x + rx];
        if (r == 0)
            return false;
        int rt = Typ(r);
        if (rt == Pt.DEST || rt == Pt.DMND || rt == Pt.BCLN || rt == Pt.CLNE || rt == Pt.PCLN || rt == Pt.PBCN)
            return false;

        if (parts[i].Life <= 0 || parts[i].Life > 37)
        {
            parts[i].Life = sim.Random.Between(30, 49);
            sim.Air.Pressure[y / Cell * XCells + x / Cell] += 60.0f;
        }
        if (rt == Pt.PLUT || rt == Pt.DEUT)
        {
            sim.Air.Pressure[y / Cell * XCells + x / Cell] += 20.0f;
            if (sim.Random.Chance(1, 2))
            {
                //@ DEST + PLUT/DEUT -> DEST + NEUT
                sim.CreatePart(Id(r), x + rx, y + ry, Pt.NEUT);
                parts[Id(r)].Temp = MaxTemp;
                sim.Air.Pressure[y / Cell * XCells + x / Cell] += 10.0f;
                parts[i].Life -= 4;
            }
        }
        else if (rt == Pt.INSL)
        {
            //@ DEST + INSL -> DEST + PLSM
            sim.CreatePart(Id(r), x + rx, y + ry, Pt.PLSM);
        }
        else if (sim.Random.Chance(1, 3))
        {
            sim.KillPart(Id(r));
            parts[i].Life -= 4 * ((elements[rt].Properties & Props.Solid) != 0 ? 3 : 1);
            if (parts[i].Life <= 0)
                parts[i].Life = 1;
        }
        else if (!sim.IsHeatInsulator(parts[Id(r)]))
            parts[Id(r)].Temp = MaxTemp;
        parts[i].Temp = MaxTemp;
        sim.Air.Pressure[y / Cell * XCells + x / Cell] = Restrict(sim.Air.Pressure[y / Cell * XCells + x / Cell] + 80.0f, MinPressure, MaxPressure);

        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Life != 0)
        {
            look.Mode |= PixelMode.Lflare;
        }
        else
        {
            look.Mode |= PixelMode.Spark;
        }
    }
}
