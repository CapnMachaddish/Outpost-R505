// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/NITR.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Nitr
{
    public static PowderElement Define() => new()
    {
        Name = "NITR",
        Colour = 0x20E010,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.5f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.92f,
        Loss = 0.97f,
        Collision = 0.0f,
        Gravity = 0.2f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Flammable = 1000,
        Explosive = 2,
        Hardness = 3,
        PhotonReflectWavelengths = 0x0007C000,
        Weight = 23,
        HeatConduct = 50,
        Properties = Props.Liquid,
        HighTemperature = 673.0f,
        HighTemperatureTransition = Pt.FIRE,
    };
}
