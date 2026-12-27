// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PLEX.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Plex
{
    public static PowderElement Define() => new()
    {
        Name = "C-4",
        Colour = 0xD080E0,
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
        Explosive = 2,
        Meltable = 50,
        Hardness = 1,
        PhotonReflectWavelengths = 0x1F00003E,
        Weight = 100,
        HeatConduct = 88,
        Properties = Props.Solid | Props.NeutronPenetrate,
        HighTemperature = 673.0f,
        HighTemperatureTransition = Pt.FIRE,
    };
}
