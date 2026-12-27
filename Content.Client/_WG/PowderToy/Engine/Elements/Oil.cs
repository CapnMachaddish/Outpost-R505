// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/OIL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Oil
{
    public static PowderElement Define() => new()
    {
        Name = "OIL",
        Colour = 0x404010,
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
        Flammable = 20,
        Hardness = 5,
        Weight = 20,
        HeatConduct = 42,
        Properties = Props.Liquid | Props.NeutronPass,
        HighTemperature = 333.0f,
        HighTemperatureTransition = Pt.GAS,
    };
}
