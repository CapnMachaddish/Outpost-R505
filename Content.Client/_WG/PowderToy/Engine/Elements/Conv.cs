// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/CONV.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Conv
{
    public static PowderElement Define() => new()
    {
        Name = "CONV",
        Colour = 0x0AAB0A,
        MenuVisible = true,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.NoCtypeDraw,
        CarriesTypeIn = (1U << FieldCtype) | (1U << FieldTmp),
        Update = Update,
        CtypeDraw = PowderElements.CtypeDrawVInCtype,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int ctype = Typ(parts[i].Ctype);
        if (ctype <= 0 || ctype >= ElementCount || !elements[ctype].Enabled || ctype == Pt.CONV)
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    var r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    int rt = Typ(r);
                    if (rt != Pt.CLNE && rt != Pt.PCLN &&
                        rt != Pt.BCLN && rt != Pt.STKM &&
                        rt != Pt.PBCN && rt != Pt.STKM2 &&
                        rt != Pt.CONV && rt < ElementCount)
                    {
                        parts[i].Ctype = rt;
                        if (rt == Pt.LIFE)
                            parts[i].Ctype |= MapId(parts[Id(r)].Ctype);
                    }
                }
            }
        }
        else
        {
            int restrictElement = sim.IsElement(parts[i].Tmp) ? parts[i].Tmp : 0;
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (x + rx >= 0 && y + ry >= 0 && x + rx < XRes && y + ry < YRes)
                    {
                        var r = sim.Photons[(y + ry) * XRes + x + rx];
                        if (r == 0 || (restrictElement != 0 && (Typ(r) == restrictElement) == (parts[i].Tmp2 == 1)))
                            r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0 || (restrictElement != 0 && (Typ(r) == restrictElement) == (parts[i].Tmp2 == 1)))
                            continue;
                        if (Typ(r) != Pt.CONV && Typ(r) != Pt.DMND && Typ(r) != ctype)
                        {
                            sim.CreatePart(Id(r), x + rx, y + ry, Typ(parts[i].Ctype), Id(parts[i].Ctype));
                        }
                    }
                }
            }
        }
        return false;
    }
}
