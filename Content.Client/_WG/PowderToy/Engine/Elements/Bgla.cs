// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BGLA.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bgla
{
    public static PowderElement Define() => new()
    {
        Name = "BGLA",
        Colour = 0x606060,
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
        Meltable = 5,
        Hardness = 0,
        Weight = 90,
        HeatConduct = 150,
        Properties = Props.Powder | Props.NeutronPass | Props.PhotonPass | Props.HotGlow | Props.Deadly,
        HighTemperature = 1973.0f,
        HighTemperatureTransition = Pt.LAVA,
    };
}
