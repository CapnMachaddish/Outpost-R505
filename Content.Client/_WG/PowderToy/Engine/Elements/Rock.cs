// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/ROCK.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Rock
{
    public static PowderElement Define() => new()
    {
        Name = "ROCK",
        Colour = 0x727272,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.94f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Meltable = 5,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 200,
        Properties = Props.Solid | Props.HotGlow,
        HighPressure = 120,
        HighPressureTransition = Pt.STNE,
        HighTemperature = 1943.15f,
        HighTemperatureTransition = Pt.LAVA,
        Graphics = Graphics,
        Create = Create,
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int z = (cpart.Tmp2 - 7) * 6; // Randomized color noise based on tmp2
        look.Red += z;
        look.Green += z;
        look.Blue += z;

        if (cpart.Temp >= 810.15) // Glows when hot, right before melting becomes bright
        {
            look.Mode |= PixelMode.FireAdd;

            look.FireAlpha = (int) ((cpart.Temp - 810.15) / 45);
            look.FireRed = look.Red;
            look.FireGreen = look.Green;
            look.FireBlue = look.Blue;
        }
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Tmp2 = sim.Random.Between(0, 10);
    }
}
