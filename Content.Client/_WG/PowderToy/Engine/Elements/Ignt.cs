// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/IGNT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Ignt
{
    public static PowderElement Define() => new()
    {
        Name = "IGNC",
        Colour = 0xC0B050,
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
        Properties = Props.Solid | Props.NeutronPenetrate | Props.SparkSettle | Props.LifeKill,
        HighTemperature = 673.0f,
        HighTemperatureTransition = Pt.FIRE,
        Update = Update,
        Default =
        {
            Life = 3,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Tmp == 0)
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
                        if (rt == Pt.FIRE || rt == Pt.PLSM || rt == Pt.SPRK || rt == Pt.LIGH || (rt == Pt.IGNT && parts[Id(r)].Life == 1))
                        {
                            parts[i].Tmp = 1;
                        }
                    }
                }
            }
        }
        else if (parts[i].Life > 0)
        {
            if (sim.Random.Chance(2, 3))
            {
                //@ IGNT -> IGNT + EMBR
                int nb = sim.CreatePart(-1, x + sim.Random.Between(-1, 1), y + sim.Random.Between(-1, 1), Pt.EMBR);
                if (nb != -1) {
                    parts[nb].Tmp = 0;
                    parts[nb].Life = 30;
                    parts[nb].Vx = (float) sim.Random.Between(-10, 10);
                    parts[nb].Vy = (float) sim.Random.Between(-10, 10);
                    parts[nb].Temp = Restrict(parts[i].Temp - 273.15f + 400.0f, MinTemp, MaxTemp);
                }
            }
            else
            {
                //@ IGNT -> IGNT + FIRE
                sim.CreatePart(-1, x + sim.Random.Between(-1, 1), y + sim.Random.Between(-1, 1), Pt.FIRE);
            }
            parts[i].Life--;
        }
        return false;
    }
}
