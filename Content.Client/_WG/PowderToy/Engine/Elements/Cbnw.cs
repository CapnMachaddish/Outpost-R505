// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/CBNW.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Cbnw
{
    public static PowderElement Define() => new()
    {
        Name = "BUBW",
        Colour = 0x2030D0,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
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
        Hardness = 20,
        Weight = 30,
        HeatConduct = 29,
        Properties = Props.Liquid | Props.Conducts | Props.LifeDec | Props.NeutronPenetrate,
        LowTemperature = 273.15f,
        LowTemperatureTransition = Pt.ICEI,
        HighTemperature = 373.0f,
        HighTemperatureTransition = Pt.WTRV,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        if (sim.Air.Pressure[y / Cell * XCells + x / Cell] <= 3)
        {
            if (sim.Air.Pressure[y / Cell * XCells + x / Cell] <= -0.5 || sim.Random.Chance(1, 4000))
            {
                //@ CBNW -> CO2
                sim.PartChangeType(i, x, y, Pt.CO2);
                parts[i].Ctype = 5;
                sim.Air.Pressure[y / Cell * XCells + x / Cell] += 0.5f;
            }
        }
        if (parts[i].Tmp2 != 20) {
            parts[i].Tmp2 -= (parts[i].Tmp2 > 20) ? 1 : -1;
        }
        else if (sim.Random.Chance(1, 200))
        {
            parts[i].Tmp2 = sim.Random.Between(0, 39);
        }

        if (parts[i].Tmp > 0)
        {
            //Explode
            if (parts[i].Tmp == 1 && sim.Random.Chance(3, 4))
            {
                //@ CBNW -> CO2
                sim.PartChangeType(i, x, y, Pt.CO2);
                parts[i].Ctype = 5;
                sim.Air.Pressure[y / Cell * XCells + x / Cell] += 0.2f;
            }
            parts[i].Tmp--;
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
                    if ((elements[Typ(r)].Properties & Props.Powder) != 0 && parts[i].Tmp == 0 && sim.Random.Chance(1, 83))
                    {
                        //Start explode
                        parts[i].Tmp = sim.Random.Between(0, 24);
                    }
                    else if ((elements[Typ(r)].Properties & Props.Solid) != 0 && Typ(r) != Pt.DMND && Typ(r) != Pt.GLAS && parts[i].Tmp == 0 && sim.Random.Chance((int) (2 - sim.Air.Pressure[y / Cell * XCells + x / Cell]), 6667))
                    {
                        //@ CBNW -> CO2
                        sim.PartChangeType(i, x, y, Pt.CO2);
                        parts[i].Ctype = 5;
                        sim.Air.Pressure[y / Cell * XCells + x / Cell] += 0.2f;
                    }
                    if (Typ(r) == Pt.CBNW)
                    {
                        if (parts[i].Tmp == 0)
                        {
                            if (parts[Id(r)].Tmp != 0)
                            {
                                parts[i].Tmp = parts[Id(r)].Tmp;
                                if (Id(r) > i) //If the other particle hasn't been life updated
                                    parts[i].Tmp--;
                            }
                        }
                        else if (parts[Id(r)].Tmp == 0)
                        {
                            parts[Id(r)].Tmp = parts[i].Tmp;
                            if (Id(r) > i) //If the other particle hasn't been life updated
                                parts[Id(r)].Tmp++;
                        }
                    }
                    else if (Typ(r) == Pt.RBDM || Typ(r) == Pt.LRBD)
                    {
                        if ((sim.Legacy || parts[i].Temp > (273.15f + 12.0f)) && sim.Random.Chance(1, 166))
                        {
                            //@ CBNW + RBDM/LRBD -> CBNW + FIRE
                            sim.PartChangeType(i, x, y, Pt.FIRE);
                            parts[i].Life = 4;
                            parts[i].Ctype = Pt.WATR;
                        }
                    }
                    else if (Typ(r) == Pt.FIRE && parts[Id(r)].Ctype != Pt.WATR) {
                        sim.KillPart(Id(r));
                        if (sim.Random.Chance(1, 50))
                        {
                            sim.KillPart(i);
                            return true;
                        }
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int z = cpart.Tmp2 - 20;//speckles!
        look.Red += z * 1;
        look.Green += z * 2;
        look.Blue += z * 8;
    }
}
