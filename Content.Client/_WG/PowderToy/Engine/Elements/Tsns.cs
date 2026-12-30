// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/TSNS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Tsns
{
    public static PowderElement Define() => new()
    {
        Name = "TSNS",
        Colour = 0xFD00D5,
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
            Tmp2 = 2,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int rd = parts[i].Tmp2;
        if (rd > 25)
            parts[i].Tmp2 = rd = 25;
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
        bool setFilt = false;
        int photonWl = 0;
        for (int rx = -rd; rx <= rd; rx++)
            for (int ry = -rd; ry <= rd; ry++)
                if (x + rx >= 0 && y + ry >= 0 && x + rx < XRes && y + ry < YRes && (rx != 0 || ry != 0))
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (parts[i].Tmp == 0 && Typ(r) != Pt.TSNS && Typ(r) != Pt.METL && parts[Id(r)].Temp > parts[i].Temp)
                        parts[i].Life = 1;
                    if (parts[i].Tmp == 2 && Typ(r) != Pt.TSNS && Typ(r) != Pt.METL && parts[Id(r)].Temp < parts[i].Temp)
                        parts[i].Life = 1;
                    if (parts[i].Tmp == 1 && Typ(r) != Pt.TSNS && Typ(r) != Pt.FILT)
                    {
                        setFilt = true;
                        photonWl = (int) parts[Id(r)].Temp;
                    }
                }
        if (setFilt)
        {
            for (int rx = -1; rx <= 1; rx++)
            {
                for (int ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        int r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        var nx = x + rx;
                        var ny = y + ry;
                        while (Typ(r) == Pt.FILT)
                        {
                            parts[Id(r)].Ctype = 0x10000000 + photonWl;
                            nx += rx;
                            ny += ry;
                            if (nx < 0 || ny < 0 || nx >= XRes || ny >= YRes)
                                break;
                            r = pmap[ny * XRes + nx];
                        }
                    }
                }
            }
        }
        return false;
    }
}
