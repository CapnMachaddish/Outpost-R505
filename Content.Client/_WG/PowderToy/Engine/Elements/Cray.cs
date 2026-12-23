// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/CRAY.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Cray
{
    public static PowderElement Define() => new()
    {
        Name = "CRAY",
        Colour = 0xBBFF00,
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
        CarriesTypeIn = 1U << FieldCtype,
        Update = Update,
        CtypeDraw = CtypeDraw,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int nxx, nyy, docontinue, nxi, nyi;
        // set ctype to things that touch it if it doesn't have one already
        if (parts[i].Ctype <= 0 || !elements[Typ(parts[i].Ctype)].Enabled)
        {
            for (int rx = -1; rx <= 1; rx++)
            {
                for (int ry = -1; ry <= 1; ry++)
                {
                    int r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) != Pt.CRAY && Typ(r) != Pt.PSCN && Typ(r) != Pt.INST && Typ(r) != Pt.METL && Typ(r) != Pt.SPRK && Typ(r) < ElementCount)
                    {
                        parts[i].Ctype = Typ(r);
                        parts[i].Temp = parts[Id(r)].Temp;
                    }
                }
            }
        }
        else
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
                        if (Typ(r) == Pt.SPRK && parts[Id(r)].Life == 3) { //spark found, start creating
                            uint colored = 0;
                            bool destroy = parts[Id(r)].Ctype == Pt.PSCN;
                            bool nostop = parts[Id(r)].Ctype == Pt.INST;
                            bool createSpark = parts[Id(r)].Ctype == Pt.INWR;
                            int partsRemaining = 255;
                            if (parts[i].Tmp != 0) //how far it shoots
                                partsRemaining = parts[i].Tmp;
                            int spacesRemaining = parts[i].Tmp2;
                            for (docontinue = 1, nxi = rx * -1, nyi = ry * -1, nxx = spacesRemaining * nxi, nyy = spacesRemaining * nyi; docontinue != 0; nyy += nyi, nxx += nxi)
                            {
                                if (!(x + nxi + nxx < XRes && y + nyi + nyy < YRes && x + nxi + nxx >= 0 && y + nyi + nyy >= 0)) {
                                    break;
                                }
                                r = pmap[(y + nyi + nyy) * XRes + x + nxi + nxx];
                                if (!sim.IsWallBlocking(x + nxi + nxx, y + nyi + nyy, Typ(parts[i].Ctype)) && (sim.Map[(y + nyi + nyy) * XRes + x + nxi + nxx] == 0 || createSpark)) { // create, also set color if it has passed through FILT
                                    int nr = sim.CreatePart(-1, x + nxi + nxx, y + nyi + nyy, Typ(parts[i].Ctype), Id(parts[i].Ctype));
                                    if (nr != -1) {
                                        if (colored != 0)
                                            parts[nr].Dcolour = colored;
                                        parts[nr].Temp = parts[i].Temp;
                                        if (parts[i].Life > 0)
                                            parts[nr].Life = parts[i].Life;
                                        if ((--partsRemaining) == 0)
                                            docontinue = 0;
                                    }
                                } else if (Typ(r) == Pt.FILT) { // get color if passed through FILT
                                    if (parts[Id(r)].Dcolour == 0xFF000000)
                                        colored = 0xFF000000;
                                    else if (parts[Id(r)].Tmp == 0)
                                    {
                                        colored = WavelengthToDecoColour(Filt.GetWavelengths(ref parts[Id(r)]));
                                    }
                                    else if (colored == 0xFF000000)
                                        colored = 0;
                                    parts[Id(r)].Life = 4;
                                } else if (Typ(r) == Pt.CRAY || nostop) {
                                    docontinue = 1;
                                } else if (destroy && r != 0 && Typ(r) != Pt.DMND) {
                                    sim.KillPart(Id(r));
                                    if ((--partsRemaining) == 0)
                                        docontinue = 0;
                                }
                                else
                                    docontinue = 0;
                                if (partsRemaining == 0)
                                    docontinue = 0;
                            }
                        }
                    }
                }
            }
        }
        return false;
    }

    public static uint WavelengthToDecoColour(int wavelength)
    {
        int colr = 0, colg = 0, colb = 0, x;
        for (x = 0; x < 12; x++) {
            colr += (wavelength >> (x + 18)) & 1;
            colb += (wavelength >> x) & 1;
        }
        for (x = 0; x < 12; x++)
            colg += (wavelength >> (x + 9)) & 1;
        x = 624 / (colr + colg + colb + 1);
        colr *= x;
        colg *= x;
        colb *= x;

        if (colr > 255) colr = 255;
        else if (colr < 0) colr = 0;
        if (colg > 255) colg = 255;
        else if (colg < 0) colg = 0;
        if (colb > 255) colb = 255;
        else if (colb < 0) colb = 0;

        return (uint) ((255 << 24) | (colr << 16) | (colg << 8) | colb);
    }

    public static bool CtypeDraw(PowderSimulation sim, int i, int t, int v)
    {
        var elements = sim.Elements;
        if (!PowderElements.CtypeDrawVInCtype(sim, i, t, v))
        {
            return false;
        }
        if (t == Pt.LIGH)
        {
            sim.Parts[i].Ctype |= MapId(30);
        }
        sim.Parts[i].Temp = elements[t].Default.Temp;
        return true;
    }
}
