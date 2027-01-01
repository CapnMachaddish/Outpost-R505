// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/CFLM.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Cflm
{
    public static PowderElement Define() => new()
    {
        Name = "CFLM",
        Colour = 0x8080FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.9f,
        AirDrag = 0.04f * Cfds,
        AirLoss = 0.97f,
        Loss = 0.20f,
        Collision = 0.0f,
        Gravity = -0.1f,
        Diffusion = 0.00f,
        HotAir = 0.0005f * Cfds,
        Hardness = 1,
        Weight = 2,
        HeatConduct = 88,
        Properties = Props.Gas | Props.LifeDec | Props.LifeKill,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Temp = 0.0f,
        },
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        Rgb color = PowderRenderer.ClfmAt(cpart.Life / 2);
        look.Red = color.Red;
        look.Green = color.Green;
        look.Blue = color.Blue;

        look.FireAlpha = 255;
        look.FireRed = look.Red;
        look.FireGreen = look.Green;
        look.FireBlue = look.Blue;

        look.Mode = PixelMode.None; //Clear default, don't draw pixel
        look.Mode |= PixelMode.FireAdd;
        //Returning 0 means dynamic, do not cache
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Life = sim.Random.Between(50, 199);
    }
}
