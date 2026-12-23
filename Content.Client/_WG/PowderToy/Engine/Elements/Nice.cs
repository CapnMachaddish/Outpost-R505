// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/NICE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Nice
{
    public static PowderElement Define() => new()
    {
        Name = "NICE",
        Colour = 0xC0E0FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = -0.0005f * Cfds,
        Hardness = 20,
        Weight = 100,
        HeatConduct = 46,
        Properties = Props.Solid,
        HighTemperature = 63.1f,
        HighTemperatureTransition = Pt.LNTG,
        Default =
        {
            Temp = 35.0f,
        },
    };
}
