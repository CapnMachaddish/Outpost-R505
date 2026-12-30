// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SLCN.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Slcn
{
    public static PowderElement Define() => new()
    {
        Name = "SLCN",
        Colour = 0xBCCDDF,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = 0.4f,
        AirDrag = 0.04f * Cfds,
        AirLoss = 0.94f,
        Loss = 0.95f,
        Collision = -0.1f,
        Gravity = 0.27f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 0,
        Weight = 90,
        HeatConduct = 100,
        Properties = Props.Powder | Props.Conducts | Props.HotGlow | Props.LifeDec,
        HighTemperature = 3538.15f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
    };

    private static readonly int[] CheckCoordsY = { 0, 0, -4, 4 };

    private static readonly int[] CheckCoordsX = { -4, 4, 0, 0 };

    private static readonly uint[] SlcnColour = {
        0x5A6679, 0x6878A1, 0xABBFDD, 0x838490,
        0xBCCDDF, 0x82A0D2, 0x5B6680, 0x232C3B,
        0x485067, 0x8B9AB6, 0xADB1C1, 0xC3C6D1,
        0x8594AD, 0x262F47, 0xA9AEBC, 0xC2E1F7,
    };

    public static void InitSparkles(PowderSimulation sim, ref Particle part)
    {
        // bits 31-20: phase increment (randomised to a value between 1 and 9)
        // bits 19-16: next colour index
        // bits 15-12: current colour index
        // bits 11-00: phase
        part.Tmp = sim.Random.Between(0x100000, 0x9FFFFF);
    }

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Tmp == 0)
        {
            InitSparkles(sim, ref parts[i]);
        }
        int phase = (parts[i].Tmp & 0xFFF) + ((parts[i].Tmp >> 20) & 0xFFF);
        if ((phase & 0x1000) != 0)
        {
            // discard current, current <- next, next <- random, wrap phase
            parts[i].Tmp = (int) (((uint) parts[i].Tmp & 0xFFF00000) | (uint) (phase & 0xFFF) | (uint) (sim.Random.Between(0, 15) << 16) | (uint) ((parts[i].Tmp >> 4) & 0xF000));
        }
        else
        {
            // update phase
            parts[i].Tmp = (int) (((uint) parts[i].Tmp & 0xFFFFF000) | (uint) phase);
        }

        if (parts[i].Life == 0 && parts[i].Temp < 373.15f)
        {
            for (int j = 0; j < 4; j++)
            {
                int n = pmap[(y + CheckCoordsY[j]) * XRes + x + CheckCoordsX[j]];
                if (n != 0 && Typ(n) == Pt.SPRK)
                {
                    ref var neighbour = ref parts[Id(n)];
                    if (neighbour.Life != 0 && neighbour.Life < 4)
                    {
                        sim.PartChangeType(i, x, y, Pt.SPRK);
                        parts[i].Life = 4;
                        parts[i].Ctype = Pt.SLCN;
                    }
                }
            }
        }

        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        Rgb curr_colour = SlcnColour[(cpart.Tmp >> 12) & 15];
        if ((cpart.Tmp & 0x800) != 0) // mix with next colour if phase is at least halfway there
        {
            Rgb next_colour = SlcnColour[(cpart.Tmp >> 16) & 15];
            curr_colour = new Rgb(
                (byte) ((curr_colour.Red + next_colour.Red) / 2),
                (byte) ((curr_colour.Green + next_colour.Green) / 2),
                (byte) ((curr_colour.Blue + next_colour.Blue) / 2)
            );
        }
        look.Red = curr_colour.Red;
        look.Green = curr_colour.Green;
        look.Blue = curr_colour.Blue;

        int rnd = (cpart.Tmp & 0xFFFF) * ((cpart.Tmp >> 16) & 0xFFFF);
        if ((rnd % 887) == 0)
        {
            look.Mode |= PixelMode.Flare | PixelMode.Glow;
        }
        if ((rnd % 593) == 0)
        {
            look.Mode |= PixelMode.Spark;
        }

    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        InitSparkles(sim, ref sim.Parts[i]);
    }
}
