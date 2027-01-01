// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LOLZ.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Lolz
{
    public static PowderElement Define() => new()
    {
        Name = "LOLZ",
        Colour = 0x569212,
        MenuVisible = false,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.00f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.0f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 40,
        Properties = Props.Solid,
        Default =
        {
            Temp = 373.0f,
        },
    };

    /// <summary>The shape each one grows into.</summary>
    public static readonly int[, ] Rules =
    {
        {0, 0, 0, 0, 0, 0, 0, 0, 0},
        {1, 0, 0, 0, 0, 0, 1, 0, 0},
        {1, 0, 0, 0, 0, 0, 1, 0, 0},
        {1, 0, 0, 1, 1, 0, 0, 1, 0},
        {1, 0, 1, 0, 0, 1, 0, 1, 0},
        {1, 0, 1, 0, 0, 1, 0, 1, 0},
        {0, 1, 0, 1, 1, 0, 0, 1, 0},
        {0, 1, 0, 0, 0, 0, 0, 1, 0},
        {0, 1, 0, 0, 0, 0, 0, 1, 0},
    };
}
