// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PLUT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Plut
{
    public static PowderElement Define() => new()
    {
        Name = "PLUT",
        Colour = 0x407020,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.4f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.4f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 0,
        PhotonReflectWavelengths = 0x001FCE00,
        Weight = 90,
        HeatConduct = 251,
        Properties = Props.Powder | Props.NeutronPass | Props.Radioactive,
        Update = Update,
        Default =
        {
            Temp = RoomTemp + 4.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        if (sim.Random.Chance(1, 100) && sim.Random.Chance((int) (5.0f * sim.Air.Pressure[y / Cell * XCells + x / Cell]), 1000))
        {
            //@ PLUT -> NEUT
            sim.CreatePart(i, x, y, Pt.NEUT);
        }
        return false;
    }
}
