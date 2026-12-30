// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FRME.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Frme
{
    public static PowderElement Define() => new()
    {
        Name = "FRME",
        Colour = 0x999988,
        MenuVisible = true,
        MenuSection = PowderMenu.Force,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid,
        Graphics = Graphics,
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Tmp != 0)
        {
            look.Red += 30;
            look.Green += 30;
            look.Blue += 30;
        }
    }
}
