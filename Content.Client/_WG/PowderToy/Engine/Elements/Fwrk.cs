// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FWRK.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Fwrk
{
    public static PowderElement Define() => new()
    {
        Name = "FWRK",
        Colour = 0x666666,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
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
        Hardness = 1,
        Weight = 97,
        HeatConduct = 100,
        Properties = Props.Powder | Props.LifeDec,
        CarriesTypeIn = 1U << FieldCtype,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var elements = sim.Elements;
        if (parts[i].Life == 0 && ((surroundSpace != 0 && parts[i].Temp > 400 && sim.Random.Chance((int) (9 + parts[i].Temp / 40), 100000)) || parts[i].Ctype == Pt.DUST))
        {
            float gx, gy, multiplier, gmax;
            int randTmp;
            sim.GetGravityField(x, y, elements[Pt.FWRK].Gravity, 1.0f, out gx, out gy);
            if (gx * gx + gy * gy < 0.001f)
            {
                float angle = sim.Random.Between(0, 6283) * 0.001f;//(in radians, between 0 and 2*pi)
                gx += Sin(angle) * elements[Pt.FWRK].Gravity * 0.5f;
                gy += Cos(angle) * elements[Pt.FWRK].Gravity * 0.5f;
            }
            gmax = Max(Abs(gx), Abs(gy));
            if (sim.EvalMove(Pt.FWRK, (int) (x - (gx / gmax) + 0.5f), (int) (y - (gy / gmax) + 0.5f)) != 0)
            {
                multiplier = 15.0f / Sqrt(gx * gx + gy * gy);

                //Some variation in speed parallel to gravity direction
                randTmp = sim.Random.Between(-100, 100);
                gx += gx * randTmp * 0.002f;
                gy += gy * randTmp * 0.002f;
                //and a bit more variation in speed perpendicular to gravity direction
                randTmp = sim.Random.Between(-100, 100);
                gx += -gy * randTmp * 0.005f;
                gy += gx * randTmp * 0.005f;

                parts[i].Life = sim.Random.Between(18, 27);
                parts[i].Ctype = 0;
                parts[i].Vx -= gx * multiplier;
                parts[i].Vy -= gy * multiplier;
                return false;
            }
        }
        if (parts[i].Life < 3 && parts[i].Life > 0)
        {
            int r = sim.Random.Between(11, 255);
            int g = sim.Random.Between(11, 255);
            int b = sim.Random.Between(11, 255);
            int n;
            float angle, magnitude;
            uint col = (uint) ((r << 16) | (g << 8) | b);
            for (n = 0; n < 40; n++)
            {
                //@ FWRK -> EMBR
                int np = sim.CreatePart(-3, x, y, Pt.EMBR);
                if (np > -1)
                {
                    magnitude = sim.Random.Between(40, 99) * 0.05f;
                    angle = sim.Random.Between(0, 6283) * 0.001f;//(in radians, between 0 and 2*pi)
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
        if (parts[i].Life >= 45)
            parts[i].Life = 0;
        return false;
    }
}
