// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GLOW.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Glow
{
    public static PowderElement Define() => new()
    {
        Name = "GLOW",
        Colour = 0x445464,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.3f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.15f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Hardness = 2,
        Weight = 40,
        HeatConduct = 44,
        Properties = Props.Liquid | Props.PhotonPass | Props.LifeDec,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = RoomTemp + 20.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;

                    if (Typ(r) == Pt.WATR && sim.Random.Chance(1, 400))
                    {
                        //@ GLOW + WATR -> DEUT
                        sim.KillPart(i);
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.DEUT);
                        parts[Id(r)].Life = 10;

                        return true;
                    }
                    else if (Typ(r) == Pt.GEL)
                    {
                        //@ GLOW + GEL -> RSST
                        sim.KillPart(i);
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.RSST);
                        parts[Id(r)].Tmp = 0;

                        return true;
                    }
                }
            }
        }
        int ctype = (int) (sim.Air.Pressure[y / Cell * XCells + x / Cell] * 16);
        if (ctype < 0)
            ctype = 0;
        parts[i].Ctype = ctype;
        parts[i].Tmp = Abs((int) ((sim.Air.Vx[y / Cell * XCells + x / Cell] + sim.Air.Vy[y / Cell * XCells + x / Cell]) * 16.0f)) + Abs((int) ((parts[i].Vx + parts[i].Vy) * 64.0f));

        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.FireRed = 16 + (int) (Restrict(cpart.Temp - (273.15f + 34.0f), 0, 128) / 2.0f);
        look.FireGreen = 16 + (int) (Restrict((float) cpart.Ctype, 0, 128) / 2.0f);
        look.FireBlue = 16 + (int) (Restrict((float) cpart.Tmp, 0, 128) / 2.0f);
        look.FireAlpha = 64;

        look.Red = (int) Restrict(64.0f + cpart.Temp - (273.15f + 34.0f), 0, 255);
        look.Green = (int) Restrict(64.0f + cpart.Ctype, 0, 255);
        look.Blue = (int) Restrict(64.0f + cpart.Tmp, 0, 255);

        int rng = ren.Random.Between(1, 32); //
        if ((look.Red + look.Green + look.Blue) > (256 + rng)) {
            look.Red -= 54;
            look.Green -= 54;
            look.Blue -= 54;
            look.Mode |= PixelMode.FireAdd;
            look.Mode |= PixelMode.Glow | PixelMode.Add;
            look.Mode &= ~PixelMode.Flat;
        } else {
            look.Mode |= PixelMode.Blur;
        }
    }
}
