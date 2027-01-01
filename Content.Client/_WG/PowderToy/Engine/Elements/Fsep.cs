// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FSEP.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Fsep
{
    public static PowderElement Define() => new()
    {
        Name = "FSEP",
        Colour = 0x63AD5F,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.7f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 27,
        Weight = 70,
        HeatConduct = 70,
        Properties = Props.Powder,
        Update = Update,
        Default =
        {
            Life = 50,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        //@ FSEP -> FSEP + PLSM
        if (parts[i].Life <= 0) {
            var r = sim.CreatePart(i, x, y, Pt.PLSM);
            if (r != -1)
                parts[r].Life = 50;
            return true;
        }
        else if (parts[i].Life < 40) {
            parts[i].Life--;
            if (sim.Random.Chance(1, 10)) {
                var r = sim.CreatePart(-1, x + sim.Random.Between(-1, 1), y + sim.Random.Between(-1, 1), Pt.PLSM);
                if (r > -1)
                    parts[r].Life = 50;
            }
        }
        else {
            for (var rx = -2; rx <= 2; rx++)
            {
                for (var ry = -2; ry <= 2; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if ((Typ(r) == Pt.SPRK || parts[i].Temp >= (273.15 + 400.0f)) && parts[i].Life > 40 && sim.Random.Chance(1, 15))
                        {
                            parts[i].Life = 39;
                        }
                    }
                }
            }
        }
        return false;
    }
}
