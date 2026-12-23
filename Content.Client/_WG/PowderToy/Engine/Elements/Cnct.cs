// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/CNCT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Cnct
{
    public static PowderElement Define() => new()
    {
        Name = "CNCT",
        Colour = 0xC0C0C0,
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
        Meltable = 2,
        Hardness = 2,
        Weight = 55,
        HeatConduct = 100,
        Properties = Props.Powder | Props.HotGlow,
        HighTemperature = 1123.0f,
        HighTemperatureTransition = Pt.LAVA,
    };
}
