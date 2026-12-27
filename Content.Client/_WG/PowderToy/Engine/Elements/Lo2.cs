// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LO2.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Lo2
{
    public static PowderElement Define() => new()
    {
        Name = "LOXY",
        Colour = 0x80A0EF,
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
        Flammable = 5000,
        Hardness = 0,
        Weight = 30,
        HeatConduct = 70,
        Properties = Props.Liquid,
        HighTemperature = 90.1f,
        HighTemperatureTransition = Pt.O2,
        Default =
        {
            Temp = 80.0f,
        },
    };
}
