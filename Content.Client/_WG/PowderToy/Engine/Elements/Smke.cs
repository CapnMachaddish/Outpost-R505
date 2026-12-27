// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SMKE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Smke
{
    public static PowderElement Define() => new()
    {
        Name = "SMKE",
        Colour = 0x222222,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 0.9f,
        AirDrag = 0.04f * Cfds,
        AirLoss = 0.97f,
        Loss = 0.20f,
        Collision = 0.0f,
        Gravity = -0.1f,
        Diffusion = 0.00f,
        HotAir = 0.001f * Cfds,
        Falldown = 1,
        Hardness = 1,
        Weight = 1,
        HeatConduct = 88,
        Properties = Props.Gas | Props.LifeDec | Props.LifeKillDec,
        HighTemperature = 625.0f,
        HighTemperatureTransition = Pt.FIRE,
        Graphics = Graphics,
        Default =
        {
            Temp = RoomTemp + 320.0f + 273.15f,
        },
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.Red = 55;
        look.Green = 55;
        look.Blue = 55;

        look.FireAlpha = 75;
        look.FireRed = 55;
        look.FireGreen = 55;
        look.FireBlue = 55;

        look.Mode = PixelMode.None; //Clear default, don't draw pixel
        look.Mode |= PixelMode.FireBlend;
        //Returning 1 means static, cache as we please
    }
}
