// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BCLN.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bcln
{
    public static PowderElement Define() => new()
    {
        Name = "BCLN",
        Colour = 0xFFD040,
        MenuVisible = true,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.97f,
        Loss = 0.50f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 12,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.PhotonPass | Props.LifeDec | Props.LifeKillDec | Props.NoCtypeDraw,
        CarriesTypeIn = 1U << FieldCtype,
        Update = Update,
        CtypeDraw = PowderElements.CtypeDrawVInTmp,
    };

    private const float Advection = 0.1f;

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        if (parts[i].Life == 0 && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 4.0f)
            parts[i].Life = sim.Random.Between(80, 119);
        if (parts[i].Life != 0)
        {
            parts[i].Vx += Advection * sim.Air.Vx[y / Cell * XCells + x / Cell];
            parts[i].Vy += Advection * sim.Air.Vy[y / Cell * XCells + x / Cell];
        }
        if (parts[i].Ctype <= 0 || parts[i].Ctype >= ElementCount || !elements[parts[i].Ctype].Enabled)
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
                    var rt = Typ(r);
                    if (rt != Pt.CLNE && rt != Pt.PCLN &&
                        rt != Pt.BCLN && rt != Pt.STKM &&
                        rt != Pt.PBCN && rt != Pt.STKM2 &&
                        rt < ElementCount)
                    {
                        parts[i].Ctype = rt;
                        if (rt == Pt.LIFE || rt == Pt.LAVA)
                            parts[i].Tmp = parts[Id(r)].Ctype;
                    }
                }
            }
        }
        else
        {
            if (parts[i].Ctype == Pt.LIFE) sim.CreatePart(-1, x + sim.Random.Between(-1, 1), y + sim.Random.Between(-1, 1), Pt.LIFE, parts[i].Tmp);
            else if (parts[i].Ctype != Pt.LIGH || sim.Random.Chance(1, 30))
            {
                int np = sim.CreatePart(-1, x + sim.Random.Between(-1, 1), y + sim.Random.Between(-1, 1), Typ(parts[i].Ctype));
                if (np >= 0)
                {
                    if (parts[i].Ctype == Pt.LAVA && parts[i].Tmp > 0 && parts[i].Tmp < ElementCount && elements[parts[i].Tmp].HighTemperatureTransition == Pt.LAVA)
                        parts[np].Ctype = parts[i].Tmp;
                }
            }
        }
        return false;
    }
}
