// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/INST.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Inst
{
    public static PowderElement Define() => new()
    {
        Name = "INST",
        Colour = 0x404039,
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
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.LifeDec,
    };
}
