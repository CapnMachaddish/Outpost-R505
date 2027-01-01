// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BIZRG.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bizrg
{
    public static PowderElement Define() => new()
    {
        Name = "BIZG",
        Colour = 0x00FFBB,
        MenuVisible = false,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 1.0f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.1f,
        Gravity = 0.0f,
        Diffusion = 2.75f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 1,
        HeatConduct = 42,
        Properties = Props.Gas,
        HighTemperature = 100.0f,
        HighTemperatureTransition = Pt.BIZR,
        Update = Bizr.Update,
        Graphics = Bizr.Graphics,
        Default =
        {
            Temp = RoomTemp - 200.0f + 273.15f,
            Ctype = 0x47FFFF,
        },
    };
}
