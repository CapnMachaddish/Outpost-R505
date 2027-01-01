// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GOO.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Goo
{
    public static PowderElement Define() => new()
    {
        Name = "GOO",
        Colour = 0x804000,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.97f,
        Loss = 0.50f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 12,
        PhotonReflectWavelengths = 0x3FFAAA00,
        Weight = 100,
        HeatConduct = 75,
        Properties = Props.Solid | Props.NeutronPenetrate | Props.LifeDec | Props.LifeKillDec,
        Update = Update,
    };

    private const float Advection = 0.1f;

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        if (parts[i].Life == 0 && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 1.0f)
            parts[i].Life = sim.Random.Between(300, 379);
        if (parts[i].Life != 0)
        {
            parts[i].Vx += Advection * sim.Air.Vx[y / Cell * XCells + x / Cell];
            parts[i].Vy += Advection * sim.Air.Vy[y / Cell * XCells + x / Cell];
        }
        return false;
    }
}
