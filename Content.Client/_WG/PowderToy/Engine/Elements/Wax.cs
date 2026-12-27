// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/WAX.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Wax
{
    public static PowderElement Define() => new()
    {
        Name = "WAX",
        Colour = 0xF0F0BB,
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
        HotAir = 0.000f * Cfds,
        Hardness = 10,
        Weight = 100,
        HeatConduct = 44,
        Properties = Props.Solid,
        HighTemperature = 319.0f,
        HighTemperatureTransition = Pt.MWAX,
    };
}
