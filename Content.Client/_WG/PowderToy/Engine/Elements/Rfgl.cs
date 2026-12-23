// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/RFGL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Rfgl
{
    public static PowderElement Define() => new()
    {
        Name = "RFGL",
        Colour = 0x84C2CF,
        MenuVisible = false,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.6f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Hardness = 21,
        Weight = 10,
        HeatConduct = 3,
        Properties = Props.Liquid | Props.Deadly,
        LowPressure = 2,
        LowPressureTransition = Pt.RFRG,
        Update = Rfrg.Update,
    };
}
