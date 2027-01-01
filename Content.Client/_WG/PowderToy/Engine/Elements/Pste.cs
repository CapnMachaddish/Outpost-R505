// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PSTE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Pste
{
    public static PowderElement Define() => new()
    {
        Name = "PSTE",
        Colour = 0xAA99AA,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.6f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Hardness = 18,
        Weight = 31,
        HeatConduct = 29,
        Properties = Props.Liquid,
        HighPressure = 0.5f,
        HighPressureTransition = Pt.PSTS,
        HighTemperature = 747.0f,
        HighTemperatureTransition = Pt.BRCK,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
        },
    };
}
