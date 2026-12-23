// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BRAY.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bray
{
    public static PowderElement Define() => new()
    {
        Name = "BRAY",
        Colour = 0xFFFFFF,
        MenuVisible = false,
        MenuSection = PowderMenu.Elec,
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
        Properties = Props.Solid | Props.LifeDec | Props.LifeKill,
        Graphics = Graphics,
        Default =
        {
            Life = 30,
        },
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int x, trans = 255;
        if (cpart.Tmp == 0)
        {
            trans = cpart.Life * 7;
            if (trans > 255) trans = 255;
            if ((cpart.Ctype & 0x3FFFFFFF) != 0) {
                look.Green = 0;
                look.Blue = 0;
                look.Red = 0;
                for (x = 0; x < 12; x++) {
                    look.Red += (cpart.Ctype >> (x + 18)) & 1;
                    look.Blue += (cpart.Ctype >> x) & 1;
                }
                for (x = 0; x < 12; x++)
                    look.Green += (cpart.Ctype >> (x + 9)) & 1;
                x = 624 / (look.Red + look.Green + look.Blue + 1);
                look.Red *= x;
                look.Green *= x;
                look.Blue *= x;
            }
        }
        else if (cpart.Tmp == 1)
        {
            trans = cpart.Life / 4;
            if (trans > 255) trans = 255;
            if ((cpart.Ctype & 0x3FFFFFFF) != 0) {
                look.Green = 0;
                look.Blue = 0;
                look.Red = 0;
                for (x = 0; x < 12; x++) {
                    look.Red += (cpart.Ctype >> (x + 18)) & 1;
                    look.Blue += (cpart.Ctype >> x) & 1;
                }
                for (x = 0; x < 12; x++)
                    look.Green += (cpart.Ctype >> (x + 9)) & 1;
                x = 624 / (look.Red + look.Green + look.Blue + 1);
                look.Red *= x;
                look.Green *= x;
                look.Blue *= x;
            }
        }
        else if (cpart.Tmp == 2)
        {
            trans = cpart.Life * 100;
            if (trans > 255) trans = 255;
            look.Red = 255;
            look.Green = 150;
            look.Blue = 50;
        }
        look.Alpha = trans;
        look.Mode &= ~PixelMode.All;
        look.Mode |= PixelMode.Blend | PixelMode.Glow;
    }
}
