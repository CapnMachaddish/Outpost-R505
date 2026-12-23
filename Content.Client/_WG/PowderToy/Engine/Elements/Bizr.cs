// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BIZR.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bizr
{
    public static PowderElement Define() => new()
    {
        Name = "BIZR",
        Colour = 0x00FF77,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.6f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Hardness = 20,
        Weight = 30,
        HeatConduct = 29,
        Properties = Props.Liquid,
        LowTemperature = 100.0f,
        LowTemperatureTransition = Pt.BIZRG,
        HighTemperature = 400.0f,
        HighTemperatureTransition = Pt.BIZRS,
        Update = Bizr.Update,
        Graphics = Bizr.Graphics,
        Default =
        {
            Ctype = 0x47FFFF,
        },
    };

    private const float Blend = 21.0f;

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Dcolour != 0)
        {
            for (var rx = -2; rx <= 2; rx++)
            {
                for (var ry = -2; ry <= 2; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if (Typ(r) != Pt.BIZR && Typ(r) != Pt.BIZRG && Typ(r) != Pt.BIZRS)
                        {
                            int tr = (int) ((parts[Id(r)].Dcolour >> 16) & 0xFF);
                            int tg = (int) ((parts[Id(r)].Dcolour >> 8) & 0xFF);
                            int tb = (int) (parts[Id(r)].Dcolour & 0xFF);
                            int ta = (int) ((parts[Id(r)].Dcolour >> 24) & 0xFF);

                            int mr = (int) ((parts[i].Dcolour >> 16) & 0xFF);
                            int mg = (int) ((parts[i].Dcolour >> 8) & 0xFF);
                            int mb = (int) (parts[i].Dcolour & 0xFF);
                            int ma = (int) ((parts[i].Dcolour >> 24) & 0xFF);

                            int nr = tr + (((mr > tr) ? 1 : 0) - ((mr < tr) ? 1 : 0)) + (int) Round((mr - tr) / Blend);
                            int ng = tg + (((mg > tg) ? 1 : 0) - ((mg < tg) ? 1 : 0)) + (int) Round((mg - tg) / Blend);
                            int nb = tb + (((mb > tb) ? 1 : 0) - ((mb < tb) ? 1 : 0)) + (int) Round((mb - tb) / Blend);
                            int na = ta + (((ma > ta) ? 1 : 0) - ((ma < ta) ? 1 : 0)) + (int) Round((ma - ta) / Blend);

                            parts[Id(r)].Dcolour = (uint) (nr << 16 | ng << 8 | nb | na << 24);
                        }
                    }
                }
            }
        }
        return false;
    }

    //BIZR, BIZRG, BIZRS
    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int x = 0;
        float brightness = Math.Abs(cpart.Vx) + Math.Abs(cpart.Vy);
        if ((cpart.Ctype & 0x3FFFFFFF) != 0)
        {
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

        if (brightness > 0)
        {
            brightness /= 5;
            look.FireAlpha = 255;
            look.FireGreen = (int) (look.Green * brightness);
            look.FireBlue = (int) (look.Blue * brightness);
            look.FireRed = (int) (look.Red * brightness);
            look.Mode |= PixelMode.FireAdd;
        }
        look.Mode |= PixelMode.Blur;
    }
}
