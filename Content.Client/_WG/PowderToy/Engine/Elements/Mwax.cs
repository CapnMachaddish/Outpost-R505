// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/MWAX.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Mwax
{
    public static PowderElement Define() => new()
    {
        Name = "MWAX",
        Colour = 0xE0E0AA,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.3f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.15f,
        Diffusion = 0.00f,
        HotAir = 0.000001f * Cfds,
        Falldown = 2,
        Flammable = 5,
        Hardness = 2,
        Weight = 25,
        HeatConduct = 44,
        Properties = Props.Liquid,
        LowTemperature = 318.0f,
        LowTemperatureTransition = Pt.WAX,
        HighTemperature = 673.0f,
        HighTemperatureTransition = Pt.FIRE,
        Default =
        {
            Temp = RoomTemp + 28.0f + 273.15f,
        },
    };
}
