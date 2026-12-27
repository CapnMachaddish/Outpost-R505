// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/WHOL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Whol
{
    public static PowderElement Define() => new()
    {
        Name = "VENT",
        Colour = 0xEFEFEF,
        MenuVisible = true,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.010f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 255,
        Properties = Props.Solid,
        Default =
        {
            Temp = RoomTemp - 16.0f + 273.15f,
        },
    };
}
