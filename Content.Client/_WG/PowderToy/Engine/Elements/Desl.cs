// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/DESL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Desl
{
    public static PowderElement Define() => new()
    {
        Name = "DESL",
        Colour = 0x440000,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 1.0f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.0f,
        HotAir = 0.0f * Cfds,
        Falldown = 2,
        Flammable = 2,
        Hardness = 5,
        Weight = 15,
        HeatConduct = 42,
        Properties = Props.Liquid,
        HighPressure = 5.0f,
        HighPressureTransition = Pt.FIRE,
        HighTemperature = 335.0f,
        HighTemperatureTransition = Pt.FIRE,
    };
}
