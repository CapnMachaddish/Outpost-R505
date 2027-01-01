// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LAVA.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Lava
{
    public static PowderElement Define() => new()
    {
        Name = "LAVA",
        Colour = 0xE05010,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.3f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.15f,
        Diffusion = 0.00f,
        HotAir = 0.0003f * Cfds,
        Falldown = 2,
        Hardness = 2,
        PhotonReflectWavelengths = 0x3FF00000,
        Weight = 45,
        HeatConduct = 60,
        Properties = Props.Liquid | Props.LifeDec,
        CarriesTypeIn = 1U << FieldCtype,
        LowTemperature = MaxTemp,
        LowTemperatureTransition = SpecialTransition,
        Update = Fire.Update,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Temp = RoomTemp + 1500.0f + 273.15f,
        },
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.Red = cpart.Life * 2 + 0xE0;
        look.Green = cpart.Life * 1 + 0x50;
        look.Blue = cpart.Life / 2 + 0x10;
        if (look.Red > 255) look.Red = 255;
        if (look.Green > 192) look.Green = 192;
        if (look.Blue > 128) look.Blue = 128;
        look.FireAlpha = 40;
        look.FireRed = look.Red;
        look.FireGreen = look.Green;
        look.FireBlue = look.Blue;
        look.Mode |= PixelMode.FireAdd;
        look.Mode |= PixelMode.Blur;
        //Returning 0 means dynamic, do not cache
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Life = sim.Random.Between(240, 359);
    }
}
