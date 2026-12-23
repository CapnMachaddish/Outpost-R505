// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SING.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Sing
{
    public static PowderElement Define() => new()
    {
        Name = "SING",
        Colour = 0x242424,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.7f,
        AirDrag = 0.36f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.80f,
        Collision = 0.1f,
        Gravity = 0.12f,
        Diffusion = 0.00f,
        HotAir = -0.001f * Cfds,
        Falldown = 1,
        Hardness = 0,
        Weight = 86,
        HeatConduct = 70,
        Properties = Props.Powder | Props.LifeDec,
        Update = Update,
        Create = Create,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int singularity = -parts[i].Life;

        if (sim.Air.Pressure[y / Cell * XCells + x / Cell] < singularity)
            sim.Air.Pressure[y / Cell * XCells + x / Cell] += 0.1f * (singularity - sim.Air.Pressure[y / Cell * XCells + x / Cell]);
        if (sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell] < singularity)
            sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell] += 0.1f * (singularity - sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell]);
        if (sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell] < singularity)
            sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell] += 0.1f * (singularity - sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell]);

        sim.Air.Pressure[y / Cell * XCells + x / Cell + 1] = Restrict(sim.Air.Pressure[y / Cell * XCells + x / Cell + 1] + 0.1f * (singularity - sim.Air.Pressure[y / Cell * XCells + x / Cell + 1]), MinPressure, MaxPressure);
        sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell + 1] = Restrict(sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell + 1] + 0.1f * (singularity - sim.Air.Pressure[(y / Cell + 1) * XCells + x / Cell + 1]), MinPressure, MaxPressure);
        sim.Air.Pressure[y / Cell * XCells + x / Cell - 1] = Restrict(sim.Air.Pressure[y / Cell * XCells + x / Cell - 1] + 0.1f * (singularity - sim.Air.Pressure[y / Cell * XCells + x / Cell - 1]), MinPressure, MaxPressure);
        sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell - 1] = Restrict(sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell - 1] + 0.1f * (singularity - sim.Air.Pressure[(y / Cell - 1) * XCells + x / Cell - 1]), MinPressure, MaxPressure);

        if (parts[i].Life < 1) {
            //Pop!
            for (var rx = -1; rx <= 1; rx++)
            {
                var crx = (x / Cell) + rx;
                for (var ry = -1; ry <= 1; ry++)
                {
                    var cry = (y / Cell) + ry;
                    if (cry >= 0 && crx >= 0 && crx < XCells && cry < YCells) {
                        sim.Air.Pressure[cry * XCells + crx] = Restrict(sim.Air.Pressure[cry * XCells + crx] + (float) parts[i].Tmp, MinPressure, MaxPressure);
                    }
                }
            }
            var spawncount = Abs(parts[i].Tmp);
            spawncount = spawncount > 255 ? 3019 : (int) (Pow((double) (spawncount / 8), 2) * Math.PI);
            for (int j = 0; j < spawncount; j++)
            {
                var nb = -1;
                switch (sim.Random.Gen() % 3)
                {
                    case 0:
                        //@ SING -> PHOT
                        nb = sim.CreatePart(-3, x, y, Pt.PHOT);
                        break;
                    case 1:
                        //@ SING -> NEUT
                        nb = sim.CreatePart(-3, x, y, Pt.NEUT);
                        break;
                    case 2:
                        //@ SING -> ELEC
                        nb = sim.CreatePart(-3, x, y, Pt.ELEC);
                        break;
                }
                if (nb != -1) {
                    parts[nb].Life = sim.Random.Between(0, 299);
                    parts[nb].Temp = MaxTemp / 2;
                    var angle = sim.Random.Uniform01() * 2.0f * MathF.PI;
                    var v = sim.Random.Uniform01() * 5.0f;
                    parts[nb].Vx = v * Cos(angle);
                    parts[nb].Vy = v * Sin(angle);
                }
                else if (sim.Full)
                    break;//if we've run out of particles, stop trying to create them - saves a lot of lag on "sing bomb" saves
            }
            sim.KillPart(i);
            return true;
        }
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) != Pt.DMND && sim.Random.Chance(1, 3))
                    {
                        if (Typ(r) == Pt.SING && parts[Id(r)].Life > 10)
                        {
                            if (parts[i].Life + parts[Id(r)].Life > 255)
                                continue;
                            parts[i].Life += parts[Id(r)].Life;
                        }
                        else
                        {
                            if (parts[i].Life + 3 > 255)
                            {
                                if (parts[Id(r)].Type != Pt.SING && sim.Random.Chance(1, 1000))
                                {
                                    int np;
                                    np = sim.CreatePart(Id(r), x + rx, y + ry, Pt.SING);
                                    parts[np].Life = sim.Random.Between(60, 109);
                                }
                                continue;
                            }
                            parts[i].Life += 3;
                            parts[i].Tmp++;
                        }
                        parts[i].Temp = Restrict(parts[Id(r)].Temp + parts[i].Temp, MinTemp, MaxTemp);
                        sim.KillPart(Id(r));
                    }
                }
            }
        }
        return false;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Life = sim.Random.Between(60, 109);
    }
}
