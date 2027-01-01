// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SALT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Salt
{
    public static PowderElement Define() => new()
    {
        Name = "SALT",
        Colour = 0xFFFFFF,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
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
        Meltable = 5,
        Hardness = 1,
        Weight = 75,
        HeatConduct = 110,
        Properties = Props.Powder,
        HighTemperature = 1173.0f,
        HighTemperatureTransition = Pt.LAVA,
    };
}
