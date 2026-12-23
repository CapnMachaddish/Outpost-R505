// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/DTEC.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Dtec
{
    public static PowderElement Define() => new()
    {
        Name = "DTEC",
        Colour = 0xFD9D18,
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
        CarriesTypeIn = 1U << FieldCtype,
        Update = Update,
        CtypeDraw = PowderElements.CtypeDrawVInTmp,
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
        if (rd > 25) parts[i].Tmp2 = rd = 25;
        if (parts[i].Life != 0)
        {
            parts[i].Life = 0;
            for (var rx = -2; rx <= 2; rx++)
            {
                for (var ry = -2; ry <= 2; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        var rt = Typ(r);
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
        for (var rx = -rd; rx < rd + 1; rx++)
        {
            for (var ry = -rd; ry < rd + 1; ry++)
            {
                if (x + rx >= 0 && y + ry >= 0 && x + rx < XRes && y + ry < YRes && (rx != 0 || ry != 0))
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == parts[i].Ctype && (parts[i].Ctype != Pt.LIFE || parts[i].Tmp == parts[Id(r)].Ctype || parts[i].Tmp == 0))
                        parts[i].Life = 1;
                    if (Typ(r) == Pt.PHOT || (Typ(r) == Pt.BRAY && parts[Id(r)].Tmp != 2) || Typ(r) == Pt.BIZR || Typ(r) == Pt.BIZRG || Typ(r) == Pt.BIZRS)
                    {
                        setFilt = true;
                        photonWl = parts[Id(r)].Ctype;
                    }
                }
            }
        }
        if (setFilt)
        {
            int nx, ny;
            for (var rx = -1; rx < 2; rx++)
            {
                for (var ry = -1; ry < 2; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        nx = x + rx;
                        ny = y + ry;
                        while (Typ(r) == Pt.FILT)
                        {
                            parts[Id(r)].Ctype = photonWl;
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
