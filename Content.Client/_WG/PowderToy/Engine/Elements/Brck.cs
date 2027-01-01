// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BRCK.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Brck
{
    public static PowderElement Define() => new()
    {
        Name = "BRCK",
        Colour = 0x808080,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.HotGlow,
        HighPressure = 8.8f,
        HighPressureTransition = Pt.STNE,
        HighTemperature = 1223.0f,
        HighTemperatureTransition = Pt.LAVA,
        Graphics = Graphics,
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Tmp == 1)
        {
            look.Mode |= PixelMode.FireAdd;
            look.Blue += 100;

            look.FireAlpha = 40;
            look.FireRed = look.Red;
            look.FireGreen = look.Green;
            look.FireBlue = look.Blue;
        }
    }
}
