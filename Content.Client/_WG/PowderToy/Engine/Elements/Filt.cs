// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FILT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Filt
{
    public static PowderElement Define() => new()
    {
        Name = "FILT",
        Colour = 0x000056,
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
        Properties = Props.Solid | Props.PhotonPass | Props.NoAmbientHeat | Props.LifeDec,
        Graphics = Graphics,
        Create = Create,
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int x, wl = Filt.GetWavelengths(ref cpart);
        look.Green = 0;
        look.Blue = 0;
        look.Red = 0;
        for (x = 0; x < 12; x++) {
            look.Red += (wl >> (x + 18)) & 1;
            look.Blue += (wl >> x) & 1;
        }
        for (x = 0; x < 12; x++)
            look.Green += (wl >> (x + 9)) & 1;
        x = 624 / (look.Red + look.Green + look.Blue + 1);
        if (cpart.Life > 0 && cpart.Life <= 4)
            look.Alpha = 127 + cpart.Life * 30;
        else
            look.Alpha = 127;
        look.Red *= x;
        look.Green *= x;
        look.Blue *= x;
        look.Mode &= ~PixelMode.All;
        look.Mode |= PixelMode.Blend;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Tmp = v;
    }

    // Returns the wavelengths in a particle after FILT interacts with it (e.g. a photon)
    // cpart is the FILT particle, origWl the original wavelengths in the interacting particle
    public static int InteractWavelengths(PowderSimulation sim, ref Particle cpart, int origWl)
    {
        int mask = 0x3FFFFFFF;
        int filtWl = Filt.GetWavelengths(ref cpart);
        switch (cpart.Tmp)
        {
            case 0:
                return filtWl; //Assign Colour
            case 1:
                return origWl & filtWl; //Filter Colour
            case 2:
                return origWl | filtWl; //Add Colour
            case 3:
                return origWl & (~filtWl); //Filter Colour the other way
            case 4:
            {
                int shift = (int) ((cpart.Temp - 273.0f) * 0.025f);
                if (shift <= 0) shift = 1;
                return (origWl << shift) & mask; // red shift
            }
            case 5:
            {
                int shift = (int) ((cpart.Temp - 273.0f) * 0.025f);
                if (shift <= 0) shift = 1;
                return (origWl >> shift) & mask; // blue shift
            }
            case 6:
                return origWl; // No change
            case 7:
                return origWl ^ filtWl; // XOR colours
            case 8:
                return (~origWl) & mask; // Invert colours
            case 9:
            {
                int t1 = (origWl & 0x0000FF) + sim.Random.Between(-2, 2);
                int t2 = ((origWl & 0x00FF00) >> 8) + sim.Random.Between(-2, 2);
                int t3 = ((origWl & 0xFF0000) >> 16) + sim.Random.Between(-2, 2);
                return (int) (((uint) origWl & 0xFF000000) | (uint) (t3 << 16) | (uint) (t2 << 8) | (uint) t1);
            }
            case 10:
            {
                long lsb = filtWl & (-filtWl);
                return (int) ((origWl * lsb) & 0x3FFFFFFF); //red shift
            }
            case 11:
            {
                long lsb = filtWl & (-filtWl);
                return (int) ((origWl / lsb) & 0x3FFFFFFF); // blue shift
            }
            default:
                return filtWl;
        }
    }

    public static int GetWavelengths(ref Particle cpart)
    {
        if ((cpart.Ctype & 0x3FFFFFFF) != 0)
        {
            return cpart.Ctype;
        }
        else
        {
            int temp_bin = (int) ((cpart.Temp - 273.0f) * 0.025f);
            if (temp_bin < 0) temp_bin = 0;
            if (temp_bin > 25) temp_bin = 25;
            return 0x1F << temp_bin;
        }
    }
}
