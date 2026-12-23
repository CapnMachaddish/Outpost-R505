// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/NSCN.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Nscn
{
    public static PowderElement Define() => new()
    {
        Name = "NSCN",
        Colour = 0x505080,
        MenuVisible = true,
        MenuSection = PowderMenu.Elec,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Meltable = 1,
        Hardness = 1,
        PhotonReflectWavelengths = 0x00000000,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.Conducts | Props.LifeDec,
        HighTemperature = 1687.0f,
        HighTemperatureTransition = Pt.LAVA,
    };
}
