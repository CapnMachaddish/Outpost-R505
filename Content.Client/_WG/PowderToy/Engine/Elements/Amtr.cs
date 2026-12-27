// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/AMTR.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Amtr
{
    public static PowderElement Define() => new()
    {
        Name = "AMTR",
        Colour = 0x808080,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.7f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.80f,
        Collision = 0.00f,
        Gravity = 0.10f,
        Diffusion = 1.00f,
        HotAir = 0.0000f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 70,
        Properties = Props.Gas,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    var rt = Typ(r);
                    if (rt != Pt.AMTR && rt != Pt.DMND && rt != Pt.CLNE && rt != Pt.PCLN && rt != Pt.VOID && rt != Pt.BHOL && rt != Pt.NBHL && rt != Pt.PRTI && rt != Pt.PRTO)
                    {
                        parts[i].Life++;
                        if (parts[i].Life == 4)
                        {
                            sim.KillPart(i);
                            return true;
                        }
                        //@ AMTR + anything -> AMTR + PHOT
                        if (sim.Random.Chance(1, 10))
                            sim.CreatePart(Id(r), x + rx, y + ry, Pt.PHOT);
                        else
                            sim.KillPart(Id(r));
                        sim.Air.Pressure[y / Cell * XCells + x / Cell] -= 2.0f;
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        // don't render AMTR as a gas
        // this function just overrides the default graphics
    }
}
