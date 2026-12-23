// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/THDR.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Thdr
{
    public static PowderElement Define() => new()
    {
        Name = "THDR",
        Colour = 0xFFFFA0,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 1.0f,
        Loss = 0.30f,
        Collision = -0.99f,
        Gravity = 0.6f,
        Diffusion = 0.62f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 1,
        HeatConduct = 1,
        Properties = Props.Powder,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = 9000.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        bool kill = false;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    var rt = Typ(r);
                    if ((elements[Typ(r)].Properties & Props.Conducts) != 0 && parts[Id(r)].Life == 0 && !(rt == Pt.WATR || rt == Pt.SLTW) && parts[Id(r)].Ctype != Pt.SPRK)
                    {
                        parts[Id(r)].Ctype = parts[Id(r)].Type;
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SPRK);
                        parts[Id(r)].Life = 4;
                        kill = true;
                    }
                    else if (rt != Pt.CLNE && rt != Pt.THDR && rt != Pt.SPRK && rt != Pt.DMND && rt != Pt.FIRE)
                    {
                        sim.Air.Pressure[y / Cell * XCells + x / Cell] = Restrict(sim.Air.Pressure[y / Cell * XCells + x / Cell] + 100.0f, MinPressure, MaxPressure);
                        if (sim.Legacy && sim.Random.Chance(1, 200))
                        {
                            //@ THDR -> FIRE
                            parts[i].Life = sim.Random.Between(120, 169);
                            sim.PartChangeType(i, x, y, Pt.FIRE);
                        }
                        else
                            kill = true;
                    }
                }
            }
        }
        if (kill) {
            sim.KillPart(i);
            return true;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.FireAlpha = 160;
        look.FireGreen = 192;
        look.FireBlue = 255;
        look.FireRed = 144;
        look.Mode |= PixelMode.FireAdd;
    }
}
