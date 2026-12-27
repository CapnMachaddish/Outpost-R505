// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/E116.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class E116
{
    public static PowderElement Define() => new()
    {
        Name = "EQVE",
        Colour = 0xFFE0A0,
        MenuVisible = false,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.7f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 30,
        Weight = 85,
        HeatConduct = 70,
        Properties = Props.Powder,
    };
}
