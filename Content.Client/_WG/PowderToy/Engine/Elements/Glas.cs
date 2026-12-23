// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GLAS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Glas
{
    public static PowderElement Define() => new()
    {
        Name = "GLAS",
        Colour = 0x404040,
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
        HeatConduct = 150,
        Properties = Props.Solid | Props.NeutronPass | Props.PhotonPass | Props.HotGlow | Props.SparkSettle,
        HighTemperature = 1973.0f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Update,
        Create = Create,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var press = (int) (sim.Air.Pressure[y / Cell * XCells + x / Cell] * 64);
        var diff = press - parts[i].Tmp3;

        // Determine whether the GLAS is chemically strengthened via .life setting. (250 = Max., 16 = Min.)
        int strength = (parts[i].Life / 120) + 16;
        if (strength < 16)
            strength = 16;
        if (diff > strength || diff < -1 * strength)
        {
            //@ GLAS -> BGLA
            sim.PartChangeType(i, x, y, Pt.BGLA);
        }
        parts[i].Tmp3 = press;

        // Liquid nitrogen condenses on chemically strengthened glass
        if (strength > 200 && parts[i].Temp < 77.0f && sim.Air.Heat[y / Cell * XCells + x / Cell] < 77.0f
                && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 5.0f && sim.Random.Chance(1, 100))
        {
            // Sample 4 adjacent cells
            var adj = sim.Random.Between(0, 3);
            var rx = (1 - 2 * (adj % 2)) * (1 - adj / 2);
            var ry = (1 - 2 * (adj % 2)) * (adj / 2);

            var r = pmap[(y + ry) * XRes + x + rx];
            // If found an empty spot around glass
            if (r == 0)
            {
                //@ GLAS -> GLAS + LNTG
                var np = sim.CreatePart(-1, x + rx, y + ry, Pt.LNTG);
                if (np > -1)
                {
                    sim.Air.Pressure[y / Cell * XCells + x / Cell] -= 1.0f;
                    parts[i].Temp += 200.0f;
                }
            }
        }

        return false;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Tmp3 = (int) (sim.Air.Pressure[y / Cell * XCells + x / Cell] * 64);
    }
}
