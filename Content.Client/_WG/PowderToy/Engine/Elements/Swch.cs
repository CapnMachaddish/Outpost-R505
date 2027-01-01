// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SWCH.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Swch
{
    public static PowderElement Define() => new()
    {
        Name = "SWCH",
        Colour = 0x103B11,
        MenuVisible = true,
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
        Properties = Props.Solid,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool IsRedBRAY(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt, int xc, int yc)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        return Typ(pmap[yc * XRes + xc]) == Pt.BRAY && parts[Id(pmap[yc * XRes + xc])].Tmp == 2;
    }

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Life > 0 && parts[i].Life != 10)
            parts[i].Life--;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    var pavg = sim.PartsAvg(i, Id(r), Pt.INSL);
                    if (pavg != Pt.INSL && pavg != Pt.RSSS)
                    {
                        var rt = Typ(r);
                        if (rt == Pt.SWCH)
                        {
                            if (parts[i].Life >= 10 && parts[Id(r)].Life < 10 && parts[Id(r)].Life > 0)
                                parts[i].Life = 9;
                            else if (parts[i].Life == 0 && parts[Id(r)].Life >= 10)
                            {
                                //Set to other particle's life instead of 10, otherwise spark loops form when SWCH is sparked while turning on
                                parts[i].Life = parts[Id(r)].Life;
                            }
                        }
                        else if (rt == Pt.SPRK && parts[i].Life == 10 && parts[Id(r)].Life > 0 && parts[Id(r)].Ctype != Pt.PSCN && parts[Id(r)].Ctype != Pt.NSCN) {
                            sim.PartChangeType(i, x, y, Pt.SPRK);
                            parts[i].Ctype = Pt.SWCH;
                            parts[i].Life = 4;
                        }
                    }
                }
            }
        }
        //turn SWCH on/off from two red BRAYS. There must be one either above or below, and one either left or right to work, and it can't come from the side, it must be a diagonal beam
        if (Typ(pmap[(y - 1) * XRes + x - 1]) == 0 && Typ(pmap[(y - 1) * XRes + x + 1]) == 0 && (IsRedBRAY(sim, i, x, y, surroundSpace, nt, x, y - 1) || IsRedBRAY(sim, i, x, y, surroundSpace, nt, x, y + 1)) && (IsRedBRAY(sim, i, x, y, surroundSpace, nt, x + 1, y) || IsRedBRAY(sim, i, x, y, surroundSpace, nt, x - 1, y)))
        {
            if (parts[i].Life == 10)
                parts[i].Life = 9;
            else if (parts[i].Life <= 5)
                parts[i].Life = 14;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Life >= 10)
        {
            look.Red = 17;
            look.Green = 217;
            look.Blue = 24;
            look.Mode |= PixelMode.Glow;
        }
    }
}
