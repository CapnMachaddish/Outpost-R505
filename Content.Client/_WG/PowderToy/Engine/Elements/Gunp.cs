// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GUNP.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Gunp
{
    public static PowderElement Define() => new()
    {
        Name = "GUN",
        Colour = 0xC0C0D0,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.7f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.94f,
        Loss = 0.80f,
        Collision = -0.1f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Flammable = 600,
        Explosive = 1,
        Hardness = 10,
        Weight = 85,
        HeatConduct = 97,
        Properties = Props.Powder,
        HighTemperature = 673.0f,
        HighTemperatureTransition = Pt.FIRE,
    };
}
