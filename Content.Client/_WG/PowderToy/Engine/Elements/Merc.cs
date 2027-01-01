// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/MERC.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Merc
{
    public static PowderElement Define() => new()
    {
        Name = "MERC",
        Colour = 0x736B6D,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.4f,
        AirDrag = 0.04f * Cfds,
        AirLoss = 0.94f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.3f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Hardness = 18,
        Weight = 91,
        HeatConduct = 251,
        Properties = Props.Liquid | Props.Conducts | Props.NeutronAbsorb | Props.LifeDec,
        Update = Update,
        Default =
        {
            Tmp = 10,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        // Max number of particles that can be condensed into one
        const int absorbScale = 10000;

        parts[i].Temp = Restrict(parts[i].Temp, MinTemp, MaxTemp);
        int maxtmp = (int) (absorbScale / (parts[i].Temp + 1)) - 1;
        int it1 = (int) parts[i].Temp + 1;
        if (it1 < 1)
            it1 = 1;

        if (sim.Random.Chance(absorbScale % it1, (uint) it1))
            maxtmp++;

        if (parts[i].Tmp < 0)
        {
            parts[i].Tmp = 0;
        }
        if (parts[i].Tmp > absorbScale)
        {
            parts[i].Tmp = absorbScale;
        }

        if (parts[i].Tmp < maxtmp)
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0 || parts[i].Tmp >= maxtmp)
                            continue;
                        if (Typ(r) == Pt.MERC && sim.Random.Chance(1, 3))
                        {
                            if ((parts[i].Tmp + parts[Id(r)].Tmp + 1) <= maxtmp)
                            {
                                parts[i].Tmp += parts[Id(r)].Tmp + 1;
                                sim.KillPart(Id(r));
                            }
                        }
                    }
                }
            }
        }
        else
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (parts[i].Tmp <= maxtmp)
                            continue;
                        if (r == 0 && parts[i].Tmp >= 1)//if nothing then create MERC
                        {
                            var np = sim.CreatePart(-1, x + rx, y + ry, Pt.MERC);
                            if (np < 0) continue;
                            parts[i].Tmp--;
                            parts[np].Temp = parts[i].Temp;
                            parts[np].Tmp = 0;
                            parts[np].Dcolour = parts[i].Dcolour;
                        }
                    }
                }
            }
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
                if (Typ(r) == Pt.MERC && parts[i].Tmp > parts[Id(r)].Tmp && parts[i].Tmp > 0)//diffusion
                {
                    int temp = parts[i].Tmp - parts[Id(r)].Tmp;
                    if (temp == 1)
                    {
                        parts[Id(r)].Tmp++;
                        parts[i].Tmp--;
                    }
                    else if (temp > 0)
                    {
                        parts[Id(r)].Tmp += temp / 2;
                        parts[i].Tmp -= temp / 2;
                    }
                }
            }
        }
        return false;
    }
}
