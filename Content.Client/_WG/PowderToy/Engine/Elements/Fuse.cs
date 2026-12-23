// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FUSE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Fuse
{
    public static PowderElement Define() => new()
    {
        Name = "FUSE",
        Colour = 0x0A5706,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.0f,
        HotAir = 0.0f * Cfds,
        Hardness = 19,
        Weight = 100,
        HeatConduct = 200,
        Properties = Props.Solid,
        Update = Update,
        Default =
        {
            Life = 50,
            Tmp = 50,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        //@ FUSE -> FUSE + PLSM
        if (parts[i].Life <= 0) {
            var r = sim.CreatePart(i, x, y, Pt.PLSM);
            if (r > -1)
                parts[r].Life = 50;
            return true;
        }
        else if (parts[i].Life < 40) {
            parts[i].Life--;
            if (sim.Random.Chance(1, 100)) {
                var r = sim.CreatePart(-1, x + sim.Random.Between(-1, 1), y + sim.Random.Between(-1, 1), Pt.PLSM);
                if (r > -1)
                    parts[r].Life = 50;
            }
        }
        if (sim.Air.Pressure[y / Cell * XCells + x / Cell] > 2.7f && parts[i].Tmp > 40)
            parts[i].Tmp = 39;
        else if (parts[i].Tmp <= 0) {
            //@ FUSE -> FSEP
            sim.CreatePart(i, x, y, Pt.FSEP);
            return true;
        }
        else if (parts[i].Tmp < 40)
            parts[i].Tmp--;

        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.SPRK || (parts[i].Temp >= (273.15 + 700.0f) && sim.Random.Chance(1, 20)))
                    {
                        if (parts[i].Life > 40)
                            parts[i].Life = 39;
                    }
                }
            }
        }
        return false;
    }
}
