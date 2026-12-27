// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PLSM.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Plsm
{
    public static PowderElement Define() => new()
    {
        Name = "PLSM",
        Colour = 0xBB99FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 0.9f,
        AirDrag = 0.04f * Cfds,
        AirLoss = 0.97f,
        Loss = 0.20f,
        Collision = 0.0f,
        Gravity = -0.1f,
        Diffusion = 0.30f,
        HotAir = 0.001f * Cfds,
        Hardness = 0,
        Weight = 1,
        HeatConduct = 5,
        Properties = Props.Gas | Props.LifeDec | Props.LifeKill,
        CarriesTypeIn = 1U << FieldCtype,
        Update = Fire.Update,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Temp = MaxTemp,
        },
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        Rgb color = PowderRenderer.PlasmaAt(cpart.Life);
        look.Red = color.Red;
        look.Green = color.Green;
        look.Blue = color.Blue;

        look.FireAlpha = 255;
        look.FireRed = look.Red;
        look.FireGreen = look.Green;
        look.FireBlue = look.Blue;

        look.Mode = PixelMode.Glow | PixelMode.Add; //Clear default, don't draw pixel
        look.Mode |= PixelMode.FireAdd;
        //Returning 0 means dynamic, do not cache
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Life = sim.Random.Between(50, 199);
    }
}
