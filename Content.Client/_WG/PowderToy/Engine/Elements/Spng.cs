// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SPNG.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Spng
{
    public static PowderElement Define() => new()
    {
        Name = "SPNG",
        Colour = 0xFFBE30,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.00f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.00f,
        Loss = 0.00f,
        Collision = 0.00f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Flammable = 20,
        Hardness = 31,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid,
        HighTemperature = 2730.0f,
        HighTemperatureTransition = Pt.FIRE,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int limit = 50;
        if (parts[i].Life < limit && sim.Air.Pressure[y / Cell * XCells + x / Cell] <= 3 && sim.Air.Pressure[y / Cell * XCells + x / Cell] >= -3 && parts[i].Temp <= 374.0f)
        {
            int absorbChanceDenom = parts[i].Life * 10000 / limit + 500;
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        switch (Typ(r))
                        {
                        case Pt.WATR:
                        case Pt.DSTW:
                        case Pt.FRZW:
                            if (parts[i].Life < limit && sim.Random.Chance(500, (uint) absorbChanceDenom))
                            {
                                parts[i].Life++;
                                sim.KillPart(Id(r));
                            }
                            break;
                        case Pt.SLTW:
                            if (parts[i].Life < limit && sim.Random.Chance(50, (uint) absorbChanceDenom))
                            {
                                parts[i].Life++;
                                if (sim.Random.Chance(3, 4))
                                    sim.KillPart(Id(r));
                                else //@ SPNG + SLTW -> SPNG + SALT
                                    sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SALT);
                            }
                            break;
                        case Pt.CBNW:
                            if (parts[i].Life < limit && sim.Random.Chance(100, (uint) absorbChanceDenom))
                            {
                                parts[i].Life++;
                                //@ SPNG + CBNW -> SPNG + CO2
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.CO2);
                            }
                            break;
                        case Pt.PSTE:
                            if (parts[i].Life < limit && sim.Random.Chance(20, (uint) absorbChanceDenom))
                            {
                                parts[i].Life++;
                                //@ SPNG + PSTE -> SPNG + CLST
                                sim.CreatePart(Id(r), x + rx, y + ry, Pt.CLST);
                            }
                            break;
                        default:
                            continue;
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
                        if (r == 0 && parts[i].Life >= 1)//if nothing then create water
                        {
                            //@ SPNG -> SPNG + WATR
                            var np = sim.CreatePart(-1, x + rx, y + ry, Pt.WATR);
                            if (np > -1) parts[i].Life--;
                        }
                    }
                }
            }
        }
        for (var trade = 0; trade < 9; trade++)
        {
            var rx = sim.Random.Between(-2, 2);
            var ry = sim.Random.Between(-2, 2);
            if (rx != 0 || ry != 0)
            {
                var r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0)
                    continue;
                if (Typ(r) == Pt.SPNG && parts[i].Life > parts[Id(r)].Life && parts[i].Life > 0)//diffusion
                {
                    var tmp2 = parts[i].Life - parts[Id(r)].Life;
                    if (tmp2 == 1)
                    {
                        parts[Id(r)].Life++;
                        parts[i].Life--;
                        trade = 9;
                    }
                    else if (tmp2 > 0)
                    {
                        parts[Id(r)].Life += tmp2 / 2;
                        parts[i].Life -= tmp2 / 2;
                        trade = 9;
                    }
                }
            }
        }
        var tmp = 0;
        if (parts[i].Life > 0)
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
                        if (Typ(r) == Pt.FIRE)
                        {
                            tmp++;
                            if (parts[Id(r)].Life > 60)
                                parts[Id(r)].Life -= parts[Id(r)].Life / 60;
                            else if (parts[Id(r)].Life > 2)
                                parts[Id(r)].Life--;
                        }
                    }
                }
            }
        }
        if (tmp != 0 && parts[i].Life > 3)
            parts[i].Life -= parts[i].Life / 3;
        if (tmp > 1)
            tmp = tmp / 2;
        if (tmp != 0 || parts[i].Temp >= 374)
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0 && parts[i].Life >= 1)//if nothing then create steam
                        {
                            //@ SPNG -> SPNG + WTRV
                            var np = sim.CreatePart(-1, x + rx, y + ry, Pt.WTRV);
                            if (np > -1)
                            {
                                parts[np].Temp = parts[i].Temp;
                                tmp--;
                                parts[i].Life--;
                                parts[i].Temp = Restrict(parts[i].Temp - 20.0f, MinTemp, MaxTemp);
                            }
                        }
                    }
                }
            }
        }
        if (tmp > 0)
        {
            if (parts[i].Life > tmp)
                parts[i].Life -= tmp;
            else
                parts[i].Life = 0;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.Red -= cpart.Life * 15;
        look.Green -= cpart.Life * 15;
        look.Blue -= cpart.Life * 15;
        if (look.Red <= 50)
            look.Red = 50;
        if (look.Green <= 50)
            look.Green = 50;
        if (look.Blue <= 20)
            look.Blue = 20;
    }
}
