// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/VOID.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class VoidElement
{
    public static PowderElement Define() => new()
    {
        Name = "VOID",
        Colour = 0x790B0B,
        MenuVisible = true,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 1.00f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = -0.0003f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid,
        CtypeDraw = PowderElements.BasicCtypeDraw,
    };
}
