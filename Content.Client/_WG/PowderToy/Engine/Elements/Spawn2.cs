// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SPAWN2.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Spawn2
{
    public static PowderElement Define() => new()
    {
        Name = "SPWN2",
        Colour = 0xAAAAAA,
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
        Properties = Props.Solid,
        Update = Update,
        CreateAllowed = CreateAllowed,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        if (sim.ElementTotals[Pt.STKM2] <= 0 && !sim.Player2.Spwn)
        {
            var si = sim.CreatePart(-1, x, y, Pt.STKM2);
            if (si >= 0) // Make old SPAWN create old stickmen
            {
                parts[si].Flags |= parts[i].Flags & FlagOldstkm;
                // Regenerate legs, since create_part didn't see FLAG_OLDSTKM
                Stkm.InitLegs(sim, sim.Player2, si);
            }
        }

        return false;
    }

    public static bool CreateAllowed(PowderSimulation sim, int i, int x, int y, int t)
    {
        return sim.ElementTotals[Pt.SPAWN2] <= 0;
    }
}
