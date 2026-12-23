// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FIRW.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Firw
{
    public static PowderElement Define() => new()
    {
        Name = "FIRW",
        Colour = 0xFFA040,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.2f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.95f,
        Collision = -0.1f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 28,
        Weight = 55,
        HeatConduct = 70,
        Properties = Props.Powder | Props.LifeDec,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        if (parts[i].Tmp <= 0)
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        var rt = Typ(r);
                        if (rt == Pt.FIRE || rt == Pt.PLSM || rt == Pt.THDR)
                        {
                            float gx, gy, multiplier;
                            sim.GetGravityField(x, y, elements[Pt.FIRW].Gravity, 1.0f, out gx, out gy);
                            if (gx * gx + gy * gy < 0.001f)
                            {
                                float angle = sim.Random.Between(0, 6283) * 0.001f;//(in radians, between 0 and 2*pi)
                                gx += Sin(angle) * elements[Pt.FIRW].Gravity * 0.5f;
                                gy += Cos(angle) * elements[Pt.FIRW].Gravity * 0.5f;
                            }
                            parts[i].Tmp = 1;
                            parts[i].Life = sim.Random.Between(20, 29);
                            multiplier = (parts[i].Life + 20) * 0.2f / Sqrt(gx * gx + gy * gy);
                            parts[i].Vx -= gx * multiplier;
                            parts[i].Vy -= gy * multiplier;
                            return false;
                        }
                    }
                }
            }
        }
        else if (parts[i].Tmp == 1) {
            if (parts[i].Life <= 0) {
                parts[i].Tmp = 2;
            } else {
                parts[i].Flags &= ~FlagStagnant;
            }
        }
        else //if (parts[i].tmp>=2)
        {
            uint col = PowderRenderer.FirwAt(sim.Random.Between(0, 199)).Pack();
            for (int n = 0; n < 40; n++)
            {
                //@ FIRW -> EMBR
                var np = sim.CreatePart(-3, x, y, Pt.EMBR);
                if (np > -1)
                {
                    var magnitude = sim.Random.Between(40, 99) * 0.05f;
                    var angle = sim.Random.Between(0, 6283) * 0.001f;//(in radians, between 0 and 2*pi)
                    parts[np].Vx = parts[i].Vx * 0.5f + Cos(angle) * magnitude;
                    parts[np].Vy = parts[i].Vy * 0.5f + Sin(angle) * magnitude;
                    parts[np].Ctype = (int) col;
                    parts[np].Tmp = 1;
                    parts[np].Life = sim.Random.Between(70, 109);
                    parts[np].Temp = (float) sim.Random.Between(5750, 6249);
                    parts[np].Dcolour = parts[i].Dcolour;
                }
            }
            sim.Air.Pressure[y / Cell * XCells + x / Cell] += 8.0f;
            sim.KillPart(i);
            return true;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Tmp > 0)
        {
            look.Mode |= PixelMode.Glow;
        }
    }
}
