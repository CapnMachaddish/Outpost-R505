// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/MORT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Mort
{
    public static PowderElement Define() => new()
    {
        Name = "MORT",
        Colour = 0xE0E0E0,
        MenuVisible = false,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 1.00f,
        Loss = 1.00f,
        Collision = -0.99f,
        Gravity = 0.0f,
        Diffusion = 0.01f,
        HotAir = 0.002f * Cfds,
        Hardness = 0,
        Weight = -1,
        HeatConduct = 60,
        Properties = Props.Gas,
        Update = Update,
        Default =
        {
            Temp = RoomTemp + 4.0f + 273.15f,
            Vx = 2.0f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        sim.CreatePart(-1, x, y - 1, Pt.SMKE);
        return false;
    }
}
