// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LNTG.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Lntg
{
    public static PowderElement Define() => new()
    {
        Name = "LN2",
        Colour = 0x80A0DF,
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
        Hardness = 0,
        Weight = 30,
        HeatConduct = 70,
        Properties = Props.Liquid,
        LowTemperature = 63.0f,
        LowTemperatureTransition = Pt.NICE,
        HighTemperature = 77.0f,
        HighTemperatureTransition = Pt.NONE,
        Default =
        {
            Temp = 70.15f,
        },
    };
}
