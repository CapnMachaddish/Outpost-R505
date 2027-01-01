// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/ARAY.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Aray
{
    public static PowderElement Define() => new()
    {
        Name = "ARAY",
        Colour = 0xFFBB00,
        MenuVisible = true,
        MenuSection = PowderMenu.Elec,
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
        HeatConduct = 0,
        Properties = Props.Solid,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int short_bray_life = parts[i].Life > 0 ? parts[i].Life : 30;
        int long_bray_life = parts[i].Life > 0 ? parts[i].Life : 1020;
        for (int rx = -1; rx <= 1; rx++)
        {
            for (int ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.SPRK && parts[Id(r)].Life == 3)
                    {
                        bool isBlackDeco = false;
                        int destroy = (parts[Id(r)].Ctype == Pt.PSCN) ? 1 : 0;
                        int nostop = (parts[Id(r)].Ctype == Pt.INST) ? 1 : 0;
                        int colored = 0, rt;
                        for (int docontinue = 1, nxx = 0, nyy = 0, nxi = rx * -1, nyi = ry * -1; docontinue != 0; nyy += nyi, nxx += nxi)
                        {
                            if (!(x + nxi + nxx < XRes && y + nyi + nyy < YRes && x + nxi + nxx >= 0 && y + nyi + nyy >= 0))
                                break;

                            r = pmap[(y + nyi + nyy) * XRes + x + nxi + nxx];
                            rt = Typ(r);
                            r = Id(r);
                            if (rt == 0)
                            {
                                int nr = sim.CreatePart(-1, x + nxi + nxx, y + nyi + nyy, Pt.BRAY);
                                if (nr != -1)
                                {
                                    // if it came from PSCN
                                    if (destroy != 0)
                                    {
                                        parts[nr].Tmp = 2;
                                        parts[nr].Life = 2;
                                    }
                                    else
                                    {
                                        parts[nr].Ctype = colored;
                                        parts[nr].Life = short_bray_life;
                                    }
                                    parts[nr].Temp = parts[i].Temp;
                                    if (isBlackDeco)
                                        parts[nr].Dcolour = 0xFF000000;
                                }
                            }
                            else if (destroy == 0)
                            {
                                if (rt == Pt.BRAY)
                                {
                                    // cases for hitting different BRAY modes
                                    switch (parts[r].Tmp)
                                    {
                                    // normal white
                                    case 0:
                                        if (nyy != 0 || nxx != 0)
                                        {
                                            parts[r].Life = long_bray_life; // makes it last a while
                                            parts[r].Tmp = 1;
                                            if (parts[r].Ctype == 0) // and colors it if it isn't already
                                                parts[r].Ctype = colored;
                                        }
                                        goto case 2;
                                    // red bray or any other random tmp mode, stop
                                    case 2:
                                    default:
                                        docontinue = 0;
                                        break;
                                    // long life, reset it
                                    case 1:
                                        parts[r].Life = long_bray_life;
                                        //docontinue = 1;
                                        break;
                                    }
                                    if (isBlackDeco)
                                        parts[r].Dcolour = 0xFF000000;
                                }
                                // get color if passed through FILT
                                else if (rt == Pt.FILT)
                                {
                                    if (parts[r].Tmp != 6)
                                    {
                                        colored = Filt.InteractWavelengths(sim, ref parts[r], colored);
                                        if (colored == 0)
                                            break;
                                    }
                                    isBlackDeco = parts[r].Dcolour == 0xFF000000;
                                    parts[r].Life = 4;
                                }
                                else if (rt == Pt.STOR)
                                {
                                    if (parts[r].Tmp != 0)
                                    {
                                        //Cause STOR to release
                                        for (int ry1 = 1; ry1 >= -1; ry1--)
                                        {
                                            for (int rx1 = 0; rx1 >= -1 && rx1 <= 1; rx1 = -rx1 - rx1 + 1)
                                            {
                                                int np = sim.CreatePart(-1, x + nxi + nxx + rx1, y + nyi + nyy + ry1, Typ(parts[r].Tmp));
                                                if (np != -1)
                                                {
                                                    parts[np].Temp = parts[r].Temp;
                                                    parts[np].Life = parts[r].Tmp2;
                                                    parts[np].Tmp = parts[r].Tmp3;
                                                    parts[np].Ctype = parts[r].Tmp4;
                                                    parts[r].Tmp = 0;
                                                    parts[r].Life = 10;
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                    else
                                    {
                                        parts[r].Life = 10;
                                    }
                                // this if prevents BRAY from stopping on certain materials
                                }
                                else if (rt != Pt.INWR && (rt != Pt.SPRK || parts[r].Ctype != Pt.INWR) && rt != Pt.ARAY && rt != Pt.WIFI && !(rt == Pt.SWCH && parts[r].Life >= 10))
                                {
                                    if (nyy != 0 || nxx != 0)
                                        sim.CreatePart(-1, x + nxi + nxx, y + nyi + nyy, Pt.SPRK);

                                    if (!(nostop != 0 && parts[r].Type == Pt.SPRK && parts[r].Ctype >= 0 && parts[r].Ctype < ElementCount && (elements[parts[r].Ctype].Properties & Props.Conducts) != 0))
                                        docontinue = 0;
                                    else
                                        docontinue = 1;
                                }
                            }
                            else if (destroy != 0)
                            {
                                if (rt == Pt.BRAY)
                                {
                                    parts[r].Tmp = 2;
                                    parts[r].Life = 1;
                                    docontinue = 1;
                                    if (isBlackDeco)
                                        parts[r].Dcolour = 0xFF000000;
                                //this if prevents red BRAY from stopping on certain materials
                                }
                                else if (rt == Pt.STOR || rt == Pt.INWR || (rt == Pt.SPRK && parts[r].Ctype == Pt.INWR) || rt == Pt.ARAY || rt == Pt.WIFI || rt == Pt.FILT || (rt == Pt.SWCH && parts[r].Life >= 10))
                                {
                                    if (rt == Pt.STOR)
                                    {
                                        parts[r].Tmp = 0;
                                        parts[r].Life = 0;
                                    }
                                    else if (rt == Pt.FILT)
                                    {
                                        isBlackDeco = parts[r].Dcolour == 0xFF000000;
                                        parts[r].Life = 2;
                                    }
                                    docontinue = 1;
                                }
                                else
                                {
                                    docontinue = 0;
                                }
                            }
                        }
                    }
                    //parts[i].life = 4;
                }
            }
        }
        return false;
    }
}
