// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LRBD.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Lrbd
{
    public static PowderElement Define() => new()
    {
        Name = "LRBD",
        Colour = 0xAAAAAA,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.3f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.15f,
        Diffusion = 0.00f,
        HotAir = 0.000001f * Cfds,
        Falldown = 2,
        Flammable = 1000,
        Explosive = 1,
        Hardness = 2,
        Weight = 45,
        HeatConduct = 170,
        Properties = Props.Liquid | Props.Conducts | Props.LifeDec,
        LowTemperature = 311.0f,
        LowTemperatureTransition = Pt.RBDM,
        HighTemperature = 961.0f,
        HighTemperatureTransition = Pt.FIRE,
        Default =
        {
            Temp = RoomTemp + 45.0f + 273.15f,
        },
    };
}
