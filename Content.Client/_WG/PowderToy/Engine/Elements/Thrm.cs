// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/THRM.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Thrm
{
    public static PowderElement Define() => new()
    {
        Name = "THRM",
        Colour = 0xA08090,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.4f,
        AirDrag = 0.04f * Cfds,
        AirLoss = 0.94f,
        Loss = 0.95f,
        Collision = -0.1f,
        Gravity = 0.3f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Meltable = 2,
        Hardness = 2,
        Weight = 90,
        HeatConduct = 211,
        Properties = Props.Powder,
    };
}
