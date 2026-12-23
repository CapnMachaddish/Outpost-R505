// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BANG.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bang
{
    public static PowderElement Define() => new()
    {
        Name = "TNT",
        Colour = 0xC05050,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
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
        HeatConduct = 88,
        Properties = Props.Solid | Props.NeutronPenetrate,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Tmp == 0)
        {
            if (parts[i].Temp >= 673.0f)
                parts[i].Tmp = 1;
            else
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
                            if (Typ(r) == Pt.FIRE || Typ(r) == Pt.PLSM || Typ(r) == Pt.SPRK || Typ(r) == Pt.LIGH)
                            {
                                parts[i].Tmp = 1;
                            }
                        }
                    }
                }
            }
        }
        else if (parts[i].Tmp == 1)
        {
            if (pmap[y * XRes + x] != 0 && Id(pmap[y * XRes + x]) == i)
            {
                sim.FloodTmp(x, y, 2);
            }
            parts[i].Tmp = 2;
        }
        else if (parts[i].Tmp == 2)
        {
            parts[i].Tmp = 3;
        }
        else
        {
            float otemp = parts[i].Temp - 273.15f;
            //Explode!!
            sim.Air.Pressure[y / Cell * XCells + x / Cell] += 0.5f;
            parts[i].Tmp = 0;
            if (sim.Random.Chance(1, 3))
            {
                if (sim.Random.Chance(1, 2))
                {
                    //@ BANG -> FIRE
                    sim.CreatePart(i, x, y, Pt.FIRE);
                }
                else
                {
                    //@ BANG -> SMKE
                    sim.CreatePart(i, x, y, Pt.SMKE);
                    parts[i].Life = sim.Random.Between(500, 549);
                }
                parts[i].Temp = Restrict((MaxTemp / 4) + otemp, MinTemp, MaxTemp);
            }
            else
            {
                if (sim.Random.Chance(1, 15))
                {
                    //@ BANG -> EMBR
                    sim.CreatePart(i, x, y, Pt.EMBR);
                    parts[i].Tmp = 0;
                    parts[i].Life = 50;
                    parts[i].Temp = Restrict((MaxTemp / 3) + otemp, MinTemp, MaxTemp);
                    parts[i].Vx = (float) sim.Random.Between(-10, 10);
                    parts[i].Vy = (float) sim.Random.Between(-10, 10);
                }
                else
                {
                    sim.KillPart(i);
                }
            }
            return true;
        }
        return false;
    }
}
