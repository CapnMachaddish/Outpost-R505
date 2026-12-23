// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GAS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Gas
{
    public static PowderElement Define() => new()
    {
        Name = "GAS",
        Colour = 0xE0FF20,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 1.0f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.1f,
        Gravity = 0.0f,
        Diffusion = 0.75f,
        HotAir = 0.001f * Cfds,
        Flammable = 600,
        Hardness = 1,
        Weight = 1,
        HeatConduct = 42,
        Properties = Props.Gas | Props.NeutronPass,
        HighPressure = 6.0f,
        HighPressureTransition = Pt.OIL,
        HighTemperature = 573.0f,
        HighTemperatureTransition = Pt.FIRE,
        Default =
        {
            Temp = RoomTemp + 2.0f + 273.15f,
        },
    };
}
