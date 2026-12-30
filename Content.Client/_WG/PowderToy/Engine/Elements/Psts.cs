// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PSTS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Psts
{
    public static PowderElement Define() => new()
    {
        Name = "PSTS",
        Colour = 0x776677,
        MenuVisible = false,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.00f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 18,
        Weight = 100,
        HeatConduct = 29,
        Properties = Props.Solid,
        LowPressure = 0.5f,
        LowPressureTransition = Pt.PSTE,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
        },
    };
}
