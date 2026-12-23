// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SHLD1.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Shld1
{
    public static PowderElement Define() => new()
    {
        Name = "SHLD",
        Colour = 0xAAAAAA,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 1.00f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid | Props.LifeDec,
        HighPressure = 7.0f,
        HighPressureTransition = Pt.NONE,
        Update = Update,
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
                    else if (Typ(r) == Pt.SPRK && parts[i].Life == 0)
                    {
                        if (sim.Random.Chance(11, 40))
                        {
                            sim.PartChangeType(i, x, y, Pt.SHLD2);
                            parts[i].Life = 7;
                        }
                        for (var nnx = -1; nnx <= 1; nnx++)
                        {
                            for (var nny = -1; nny <= 1; nny++)
                            {
                                if (pmap[(y + ry + nny) * XRes + x + rx + nnx] == 0)
                                {
                                    sim.CreatePart(-1, x + rx + nnx, y + ry + nny, Pt.SHLD1);
                                    //parts[ID(pmap[y+ny+nny][x+nx+nnx])].life=7;
                                }
                            }
                        }
                    }
                    else if (Typ(r) == Pt.SHLD3 && sim.Random.Chance(2, 5))
                    {
                        sim.PartChangeType(i, x, y, Pt.SHLD2);
                        parts[i].Life = 7;
                    }
                }
            }
        }
        return false;
    }
}
