// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/RBDM.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Rbdm
{
    public static PowderElement Define() => new()
    {
        Name = "RBDM",
        Colour = 0xCCCCCC,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Flammable = 1000,
        Explosive = 1,
        Meltable = 50,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 240,
        Properties = Props.Solid | Props.Conducts | Props.LifeDec,
        HighTemperature = 312.0f,
        HighTemperatureTransition = Pt.LRBD,
    };
}
