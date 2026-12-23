// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PCLN.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Pcln
{
    public static PowderElement Define() => new()
    {
        Name = "PCLN",
        Colour = 0x3B3B0A,
        MenuVisible = true,
        MenuSection = PowderMenu.Powered,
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
        Properties = Props.Solid | Props.PhotonPass | Props.NoCtypeDraw,
        CarriesTypeIn = 1U << FieldCtype,
        Update = Update,
        Graphics = Graphics,
        CtypeDraw = Pcln.CtypeDraw,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        if (parts[i].Life > 0 && parts[i].Life != 10)
            parts[i].Life--;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.SPRK)
                    {
                        if (parts[Id(r)].Life > 0 && parts[Id(r)].Life < 4)
                        {
                            if (parts[Id(r)].Ctype == Pt.PSCN)
                                parts[i].Life = 10;
                            else if (parts[Id(r)].Ctype == Pt.NSCN)
                                parts[i].Life = 9;
                        }
                    }
                    else if (Typ(r) == Pt.PCLN)
                    {
                        if (parts[i].Life == 10 && parts[Id(r)].Life < 10 && parts[Id(r)].Life > 0)
                            parts[i].Life = 9;
                        else if (parts[i].Life == 0 && parts[Id(r)].Life == 10)
                            parts[i].Life = 10;
                    }
                }
            }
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
                        rt != Pt.BCLN && rt != Pt.SPRK &&
                        rt != Pt.NSCN && rt != Pt.PSCN &&
                        rt != Pt.STKM && rt != Pt.STKM2 &&
                        rt != Pt.PBCN && rt < ElementCount)
                    {
                        parts[i].Ctype = rt;
                        if (rt == Pt.LIFE || rt == Pt.LAVA)
                            parts[i].Tmp = parts[Id(r)].Ctype;
                    }
                }
            }
        }
        if (parts[i].Ctype > 0 && parts[i].Ctype < ElementCount && elements[parts[i].Ctype].Enabled && parts[i].Life == 10)
        {
            if (parts[i].Ctype == Pt.PHOT) {//create photons a different way
                for (var rx = -1; rx <= 1; rx++)
                {
                    for (var ry = -1; ry <= 1; ry++)
                    {
                        if (rx != 0 || ry != 0)
                        {
                            int r = sim.CreatePart(-1, x + rx, y + ry, Pt.PHOT);
                            if (r != -1)
                            {
                                parts[r].Vx = (float) (rx * 3);
                                parts[r].Vy = (float) (ry * 3);
                                if (r > i)
                                {
                                    // Make sure movement doesn't happen until next frame, to avoid gaps in the beams of photons produced
                                    parts[r].Flags |= FlagSkipmove;
                                }
                            }
                        }
                    }
                }
            }
            else if (parts[i].Ctype == Pt.LIFE)//create life a different way
            {
                for (var rx = -1; rx <= 1; rx++)
                {
                    for (var ry = -1; ry <= 1; ry++)
                    {
                        sim.CreatePart(-1, x + rx, y + ry, Pt.LIFE, parts[i].Tmp);
                    }
                }
            }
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

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int lifemod = (cpart.Life > 10 ? 10 : cpart.Life) * 10;
        look.Red += lifemod;
        look.Green += lifemod;
    }

    public static bool CtypeDraw(PowderSimulation sim, int i, int t, int v)
    {
        if (t == Pt.PSCN || t == Pt.NSCN || t == Pt.SPRK)
        {
            return false;
        }
        return PowderElements.CtypeDrawVInTmp(sim, i, t, v);
    }
}
