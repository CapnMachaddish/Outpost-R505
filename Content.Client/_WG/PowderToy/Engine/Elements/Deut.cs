// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/DEUT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Deut
{
    public static PowderElement Define() => new()
    {
        Name = "DEUT",
        Colour = 0x00153F,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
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
        Hardness = 19,
        Weight = 31,
        HeatConduct = 251,
        Properties = Props.Liquid | Props.NeutronPass,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
            Life = 10,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var gravtot = Abs(sim.GravityX[y / Cell * XCells + x / Cell]) +
                    Abs(sim.GravityY[y / Cell * XCells + x / Cell]);
        // Prevent division by 0
        float temp = Max(1.0f, parts[i].Temp + 1);
        var maxlife = (int) ((10000 / (temp + 1)) - 1);
        if (sim.Random.Chance(10000 % (int) (temp + 1), (uint) ((int) (temp + 1))))
            maxlife++;
        // Compress when Newtonian gravity is applied
        // multiplier=1 when gravtot=0, multiplier -> 5 as gravtot -> inf
        maxlife = maxlife * (int) (5.0f - 8.0f / (gravtot + 2.0f));
        if (parts[i].Life < maxlife)
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0 || parts[i].Life >= maxlife)
                            continue;
                        if (Typ(r) == Pt.DEUT && sim.Random.Chance(1, 3))
                        {
                            // If neighbour life+1 fits in the free capacity for this particle, absorb neighbour
                            // Condition is written in this way so that large neighbour life values don't cause integer overflow
                            if (parts[Id(r)].Life <= maxlife - parts[i].Life - 1)
                            {
                                parts[i].Life += parts[Id(r)].Life + 1;
                                sim.KillPart(Id(r));
                            }
                        }
                    }
                }
            }
        }
        else
        {
            void TryExpand()
            {
                for (var rx = -1; rx <= 1; rx++)
                {
                    for (var ry = -1; ry <= 1; ry++)
                    {
                        if (rx != 0 || ry != 0)
                        {
                            //Leave if there is nothing to do
                            if (parts[i].Life <= maxlife)
                            {
                                return;
                            }
                            var r = pmap[(y + ry) * XRes + x + rx];
                            if (r == 0 && parts[i].Life >= 1)//if nothing then create deut
                            {
                                var np = sim.CreatePart(-1, x + rx, y + ry, Pt.DEUT);
                                if (np < 0) continue;
                                parts[i].Life--;
                                parts[np].Temp = parts[i].Temp;
                                parts[np].Life = 0;
                            }
                        }
                    }
                }
            }
            TryExpand();
        }
        for (var trade = 0; trade < 4; trade++)
        {
            var rx = sim.Random.Between(-2, 2);
            var ry = sim.Random.Between(-2, 2);
            if (rx != 0 || ry != 0)
            {
                var r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0)
                    continue;
                if (Typ(r) == Pt.DEUT && parts[i].Life > parts[Id(r)].Life && parts[i].Life > 0)//diffusion
                {
                    int temp2 = parts[i].Life - parts[Id(r)].Life;
                    if (temp2 == 1)
                    {
                        parts[Id(r)].Life++;
                        parts[i].Life--;
                    }
                    else if (temp2 > 0)
                    {
                        parts[Id(r)].Life += temp2 / 2;
                        parts[i].Life -= temp2 / 2;
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Life >= 240)
        {
            look.FireAlpha = 60;
            look.FireRed = look.Red += 255;
            look.FireGreen = look.Green += 255;
            look.FireBlue = look.Blue += 255;
            look.Mode |= PixelMode.Glow | PixelMode.FireAdd;
        }
        else if (cpart.Life > 0)
        {
            look.Red += cpart.Life * 1;
            look.Green += cpart.Life * 2;
            look.Blue += cpart.Life * 3;
            look.Mode |= PixelMode.Blur;
        }
        else
        {
            look.Mode |= PixelMode.Blur;
        }
    }
}
