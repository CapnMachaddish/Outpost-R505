// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BOYL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Boyl
{
    public static PowderElement Define() => new()
    {
        Name = "BOYL",
        Colour = 0x0A3200,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 1.0f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.1f,
        Gravity = 0.0f,
        Diffusion = 0.18f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 1,
        HeatConduct = 42,
        Properties = Props.Gas,
        Update = Update,
        Default =
        {
            Temp = RoomTemp + 2.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        float limit = parts[i].Temp / 100;
        if (sim.Air.Pressure[y / Cell * XCells + x / Cell] < limit)
            sim.Air.Pressure[y / Cell * XCells + x / Cell] += 0.001f * (limit - sim.Air.Pressure[y / Cell * XCells + x / Cell]);
        if (sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell] < limit)
            sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell] += 0.001f * (limit - sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell]);
        if (sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell] < limit)
            sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell] += 0.001f * (limit - sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell]);

        sim.Air.Pressure[y / Cell * XCells + x / Cell + 1] += 0.001f * (limit - sim.Air.Pressure[y / Cell * XCells + x / Cell + 1]);
        sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell + 1] += 0.001f * (limit - sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell + 1]);
        sim.Air.Pressure[y / Cell * XCells + x / Cell - 1] += 0.001f * (limit - sim.Air.Pressure[y / Cell * XCells + x / Cell - 1]);
        sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell - 1] += 0.001f * (limit - sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell - 1]);

        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.WATR)
                    {
                        //@ BOYL + WATR -> BOYL + FOG
                        if (sim.Random.Chance(1, 30))
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.FOG);
                    }
                    else if (Typ(r) == Pt.O2)
                    {
                        //@ BOYL + O2 -> WATR
                        if (sim.Random.Chance(1, 9))
                        {
                            sim.KillPart(Id(r));
                            sim.PartChangeType(i, x, y, Pt.WATR);
                            sim.Air.Pressure[y / Cell * XCells + x / Cell] = (float) (sim.Air.Pressure[y / Cell * XCells + x / Cell] + 4.0);
                            return true;
                        }
                    }
                }
            }
        }
        return false;
    }
}
