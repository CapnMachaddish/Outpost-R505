// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BVBR.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bvbr
{
    public static PowderElement Define() => new()
    {
        Name = "BVBR",
        Colour = 0x005000,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.3f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.15f,
        Diffusion = 0.00f,
        HotAir = 0.0000f * Cfds,
        Falldown = 1,
        Hardness = 0,
        Weight = 67,
        HeatConduct = 164,
        Properties = Props.Powder | Props.LifeDec,
        Update = Vibr.Update,
        Graphics = Vibr.Graphics,
        Default =
        {
            Temp = 273.15f,
        },
    };
}
