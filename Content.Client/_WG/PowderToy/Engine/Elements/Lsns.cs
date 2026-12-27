// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LSNS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Lsns
{
    public static PowderElement Define() => new()
    {
        Name = "LSNS",
        Colour = 0x336699,
        MenuVisible = true,
        MenuSection = PowderMenu.Sensor,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid,
        Update = Update,
        Default =
        {
            Temp = 4.0f + 273.15f,
            Tmp2 = 2,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int rd = parts[i].Tmp2;
        if (rd > 25) parts[i].Tmp2 = rd = 25;
        if (parts[i].Life != 0)
        {
            parts[i].Life = 0;
            for (int rx = -2; rx <= 2; rx++)
            {
                for (int ry = -2; ry <= 2; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        int r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            r = sim.Photons[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        int rt = Typ(r);
                        var pavg = sim.PartsAvg(i, Id(r), Pt.INSL);
                        if (pavg != Pt.INSL && pavg != Pt.RSSS)
                        {
                            if ((elements[rt].Properties & Props.Conducts) != 0 && !(rt == Pt.WATR || rt == Pt.SLTW || rt == Pt.NTCT || rt == Pt.PTCT || rt == Pt.INWR) && parts[Id(r)].Life == 0)
                            {
                                parts[Id(r)].Life = 4;
                                parts[Id(r)].Ctype = rt;
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SPRK);
                            }
                        }
                    }
                }
            }
        }
        bool doSerialization = false;
        bool doDeserialization = false;
        int life = 0;
        for (int rx = -rd; rx < rd + 1; rx++)
        {
            for (int ry = -rd; ry < rd + 1; ry++)
            {
                if (x + rx >= 0 && y + ry >= 0 && x + rx < XRes && y + ry < YRes && (rx != 0 || ry != 0))
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;

                    switch (parts[i].Tmp)
                    {
                    case 1:
                        // .life serialization into FILT
                        if (Typ(r) != Pt.LSNS && Typ(r) != Pt.FILT && parts[Id(r)].Life >= 0)
                        {
                            doSerialization = true;
                            life = parts[Id(r)].Life;
                        }
                        break;
                    case 3:
                        // .life deserialization
                        if (Typ(r) == Pt.FILT)
                        {
                            doDeserialization = true;
                            life = parts[Id(r)].Ctype;
                        }
                        break;
                    case 2:
                        // Invert mode
                        if (Typ(r) != Pt.METL && parts[Id(r)].Life <= parts[i].Temp - 273.15)
                            parts[i].Life = 1;
                        break;
                    default:
                        // Normal mode
                        if (Typ(r) != Pt.METL && parts[Id(r)].Life > parts[i].Temp - 273.15)
                            parts[i].Life = 1;
                        break;
                    }
                }
            }
        }

        for (int rx = -1; rx <= 1; rx++)
        {
            for (int ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    int nx = x + rx;
                    int ny = y + ry;
                    // .life serialization.
                    if (doSerialization)
                    {
                        while (Typ(r) == Pt.FILT)
                        {
                            parts[Id(r)].Ctype = 0x10000000 + life;
                            nx += rx;
                            ny += ry;
                            if (nx < 0 || ny < 0 || nx >= XRes || ny >= YRes)
                                break;
                            r = pmap[ny * XRes + nx];
                        }
                    }
                    // .life deserialization.
                    else if (doDeserialization)
                    {
                        if (Typ(r) != Pt.FILT)
                            parts[Id(r)].Life = life - 0x10000000;
                    }
                }
            }
        }

        return false;
    }
}
