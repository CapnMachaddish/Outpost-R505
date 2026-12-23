// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BIZRS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bizrs
{
    public static PowderElement Define() => new()
    {
        Name = "BIZS",
        Colour = 0x00E455,
        MenuVisible = false,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid,
        LowTemperature = 400.0f,
        LowTemperatureTransition = Pt.BIZR,
        Update = Bizr.Update,
        Graphics = Bizr.Graphics,
        Default =
        {
            Temp = RoomTemp + 300.0f + 273.15f,
            Ctype = 0x47FFFF,
        },
    };
}
