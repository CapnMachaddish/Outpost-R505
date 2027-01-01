// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GBMB.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Gbmb
{
    public static PowderElement Define() => new()
    {
        Name = "GBMB",
        Colour = 0x1144BB,
        MenuVisible = true,
        MenuSection = PowderMenu.Force,
        Enabled = true,
        Advection = 0.6f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 20,
        Weight = 30,
        HeatConduct = 29,
        Properties = Props.Powder | Props.LifeDec | Props.LifeKillDec,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Life <= 0)
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) != Pt.BOMB && Typ(r) != Pt.GBMB &&
                    Typ(r) != Pt.CLNE && Typ(r) != Pt.PCLN &&
                    Typ(r) != Pt.DMND)
                    {
                        parts[i].Life = 60;
                        break;
                    }
                }
            }
        }
        if (parts[i].Life > 20)
        {
            sim.GravityMass[y / Cell * XCells + x / Cell] = 20;
        }
        else if (parts[i].Life >= 1)
        {
            sim.GravityMass[y / Cell * XCells + x / Cell] = -80;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Life <= 0) {
            look.Mode |= PixelMode.Flare;
        }
        else
        {
            look.Mode |= PixelMode.Spark;
        }
    }
}
