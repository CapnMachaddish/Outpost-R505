// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/VRSG.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Vrsg
{
    public static PowderElement Define() => new()
    {
        Name = "VRSG",
        Colour = 0xFE68FE,
        MenuVisible = false,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 1.0f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.1f,
        Gravity = 0.0f,
        Diffusion = 0.75f,
        HotAir = 0.000f * Cfds,
        Flammable = 500,
        Hardness = 0,
        Weight = 1,
        HeatConduct = 251,
        Properties = Props.Gas | Props.Deadly,
        CarriesTypeIn = 1U << FieldTmp2,
        LowTemperature = 673.0f,
        LowTemperatureTransition = Pt.VIRS,
        Update = Virs.Update,
        Graphics = Graphics,
        Default =
        {
            Temp = 522.0f + 273.15f,
            Tmp4 = 250,
        },
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.Mode &= ~PixelMode.All;
        look.Mode |= PixelMode.FireBlend;
        look.FireRed = look.Red / 2;
        look.FireGreen = look.Green / 2;
        look.FireBlue = look.Blue / 2;
        look.FireAlpha = 125;
        look.Mode |= PixelMode.NoDecoration;
    }
}
