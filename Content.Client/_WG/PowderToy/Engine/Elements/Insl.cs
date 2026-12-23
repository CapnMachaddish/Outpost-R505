// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/INSL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Insl
{
    public static PowderElement Define() => new()
    {
        Name = "INSL",
        Colour = 0x9EA3B6,
        MenuVisible = true,
        MenuSection = PowderMenu.Elec,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Flammable = 7,
        Hardness = 10,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid,
    };
}
