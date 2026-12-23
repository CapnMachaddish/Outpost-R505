// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/POLO.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Polo
{
    public static PowderElement Define() => new()
    {
        Name = "POLO",
        Colour = 0x506030,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.4f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.4f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Meltable = 1,
        Hardness = 0,
        PhotonReflectWavelengths = 0x000FF200,
        Weight = 90,
        HeatConduct = 251,
        Properties = Props.Powder | Props.NeutronPass | Props.Radioactive | Props.LifeDec | Props.Deadly,
        HighTemperature = 526.95f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = 388.15f,
        },
    };

    private const int Cooldown = 15;
    private const int Limit = 5;

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        int r = sim.Photons[y * XRes + x];
        if (parts[i].Tmp < Limit && parts[i].Life == 0)
        {
            if (sim.Random.Chance(1, 10000) && parts[i].Tmp == 0)
            {
                //@ POLO -> POLO + NEUT
                int s = sim.CreatePart(-3, x, y, Pt.NEUT);
                if (s >= 0)
                {
                    parts[i].Life = Cooldown;
                    parts[i].Tmp++;

                    parts[i].Temp = ((parts[i].Temp + parts[s].Temp) + 600.0f) / 2.0f;
                    parts[s].Temp = parts[i].Temp;
                }
            }

            if (r != 0 && sim.Random.Chance(1, 100))
            {
                //@ POLO -> POLO + NEUT
                int s = sim.CreatePart(-3, x, y, Pt.NEUT);
                if (s >= 0)
                {
                    parts[i].Temp = ((parts[i].Temp + parts[Id(r)].Temp + parts[Id(r)].Temp) + 600.0f) / 3.0f;
                    parts[i].Life = Cooldown;
                    parts[i].Tmp++;

                    parts[Id(r)].Temp = parts[i].Temp;

                    parts[s].Temp = parts[i].Temp;
                    parts[s].Vx = parts[Id(r)].Vx;
                    parts[s].Vy = parts[Id(r)].Vy;
                }
            }
        }
        if (parts[i].Tmp2 >= 10)
        {
            //@ POLO -> PLUT
            sim.PartChangeType(i, x, y, Pt.PLUT);
            parts[i].Temp = (parts[i].Temp + 600.0f) / 2.0f;
            return true;
        }
        if (Typ(r) == Pt.PROT)
        {
            parts[i].Tmp2++;
            sim.KillPart(Id(r));
        }
        if (parts[i].Temp < 388.15f)
        {
            parts[i].Temp += 0.2f;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Tmp >= Limit)
        {
            look.Red = 0x70;
            look.Green = 0x70;
            look.Blue = 0x70;
        }
        else
            look.Mode |= PixelMode.Glow;

    }
}
