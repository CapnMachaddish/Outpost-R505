// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BCOL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bcol
{
    public static PowderElement Define() => new()
    {
        Name = "BCOL",
        Colour = 0x333333,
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
        Hardness = 2,
        PhotonReflectWavelengths = 0x00000000,
        Weight = 90,
        HeatConduct = 150,
        Properties = Props.Powder,
        Update = Coal.Update,
        Graphics = Coal.Graphics,
        Default =
        {
            Life = 110,
        },
    };
}
