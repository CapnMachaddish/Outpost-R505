// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/VSNS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Vsns
{
    public static PowderElement Define() => new()
    {
        Name = "VSNS",
        Colour = 0x7C9C00,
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
        float Vs = 0;
        for (int rx = -rd; rx < rd + 1; rx++)
            for (int ry = -rd; ry < rd + 1; ry++)
                if (x + rx >= 0 && y + ry >= 0 && x + rx < XRes && y + ry < YRes && (rx != 0 || ry != 0))
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    float Vx = parts[Id(r)].Vx;
                    float Vy = parts[Id(r)].Vy;
                    float Vm = (float) Math.Sqrt(Vx * Vx + Vy * Vy);

                    switch (parts[i].Tmp)
                    {
                    case 1:
                        // serialization
                        if (Typ(r) != Pt.VSNS && Typ(r) != Pt.FILT && (elements[Typ(r)].Properties & Props.Solid) == 0)
                        {
                            doSerialization = true;
                            Vs = Vm;
                        }
                        break;
                    case 3:
                        // deserialization
                        if (Typ(r) == Pt.FILT)
                        {
                            int vel = parts[Id(r)].Ctype - 0x10000000;
                            if (vel >= 0 && vel < MaxVelocity)
                            {
                                doDeserialization = true;
                                Vs = (float) vel;
                            }
                        }
                        break;
                    case 2:
                        // Invert mode
                        if ((elements[Typ(r)].Properties & Props.Solid) == 0 && Vm <= parts[i].Temp - 273.15)
                            parts[i].Life = 1;
                        break;
                    default:
                        // Normal mode
                        if ((elements[Typ(r)].Properties & Props.Solid) == 0 && Vm > parts[i].Temp - 273.15)
                            parts[i].Life = 1;
                        break;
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
                    //Serialization.
                    if (doSerialization)
                    {
                        while (Typ(r) == Pt.FILT)
                        {
                            parts[Id(r)].Ctype = 0x10000000 + (int) (Vs + 0.5f);
                            nx += rx;
                            ny += ry;
                            if (nx < 0 || ny < 0 || nx >= XRes || ny >= YRes)
                                break;
                            r = pmap[ny * XRes + nx];
                        }
                    }
                    //Deserialization.
                    if (doDeserialization)
                    {
                        if (Typ(r) != Pt.FILT && (elements[Typ(r)].Properties & Props.Solid) == 0)
                        {
                            float Vx = parts[Id(r)].Vx;
                            float Vy = parts[Id(r)].Vy;
                            float Vm = (float) Math.Sqrt(Vx * Vx + Vy * Vy);
                            if (Vm > 0)
                            {
                                parts[Id(r)].Vx *= Vs / Vm;
                                parts[Id(r)].Vy *= Vs / Vm;
                            }
                            break;
                        }
                    }
                }
            }
        }

        return false;
    }
}
