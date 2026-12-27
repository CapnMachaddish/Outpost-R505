// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SHLD3.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Shld3
{
    public static PowderElement Define() => new()
    {
        Name = "SHD3",
        Colour = 0x444444,
        MenuVisible = false,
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
        HighPressure = 25.0f,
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
                    {
                        if (sim.Random.Chance(1, 2500))
                        {
                            var np = sim.CreatePart(-1, x + rx, y + ry, Pt.SHLD1);
                            if (np < 0) continue;
                            parts[np].Life = 7;
                            sim.PartChangeType(i, x, y, Pt.SHLD2);
                        }
                        continue;
                    }
                    if (Typ(r) == Pt.SHLD1 && parts[i].Life > 3)
                    {
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SHLD2);
                        parts[Id(r)].Life = 7;
                    }
                    else if (Typ(r) == Pt.SPRK && parts[i].Life == 0)
                    {
                        if (sim.Random.Chance(3, 500))
                        {
                            sim.PartChangeType(i, x, y, Pt.SHLD4);
                            parts[i].Life = 7;
                        }
                        for (var nnx = -1; nnx <= 1; nnx++)
                        {
                            for (var nny = -1; nny <= 1; nny++)
                            {
                                if (pmap[(y + ry + nny) * XRes + x + rx + nnx] == 0)
                                {
                                    var np = sim.CreatePart(-1, x + rx + nnx, y + ry + nny, Pt.SHLD1);
                                    if (np < 0) continue;
                                    parts[np].Life = 7;
                                }
                            }
                        }
                    }
                }
            }
        }
        return false;
    }
}
