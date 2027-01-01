// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/RSSS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Rsss
{
    public static PowderElement Define() => new()
    {
        Name = "RSSS",
        Colour = 0xC43626,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 130,
        Properties = Props.Solid | Props.NeutronPass,
        CarriesTypeIn = (1U << FieldCtype) | (1U << FieldTmp),
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        for (int rx = -1; rx < 2; rx++)
        {
            for (int ry = -1; ry < 2; ry++)
            {
                var r = pmap[(y + ry) * XRes + x + rx];

                if (r == 0)
                    continue;

                // Set RSSS ctype from nearby clone
                if (Typ(r) == Pt.CLNE || Typ(r) == Pt.PCLN)
                {
                    if (parts[Id(r)].Ctype != Pt.RSSS)
                        parts[i].Ctype = parts[Id(r)].Ctype;
                }

                // Set RSSS tmp from nearby breakable clone
                if (Typ(r) == Pt.BCLN || Typ(r) == Pt.PBCN)
                {
                    if (parts[Id(r)].Ctype != Pt.RSSS)
                        parts[i].Tmp = parts[Id(r)].Ctype;
                }
            }
        }

        //Block air like TTAN
        sim.Air.BlockAir[y / Cell * XCells + x / Cell] = true;
        sim.Air.BlockHeat[y / Cell * XCells + x / Cell] = 0x8;

        return false;
    }
}
