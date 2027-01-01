// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/NWHL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Nwhl
{
    public static PowderElement Define() => new()
    {
        Name = "WHOL",
        Colour = 0xFFFFFF,
        MenuVisible = true,
        MenuSection = PowderMenu.Special,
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
        HeatConduct = 186,
        Properties = Props.Solid,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        if (parts[i].Tmp != 0)
        {
            sim.GravityMass[y / Cell * XCells + x / Cell] -= Restrict(0.001f * parts[i].Tmp, 0.1f, 51.2f);
        }
        else
        {
            sim.GravityMass[y / Cell * XCells + x / Cell] -= 0.1f;
        }
        return false;
    }
}
