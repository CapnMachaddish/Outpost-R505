// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LDTC.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Ldtc
{
    public static PowderElement Define() => new()
    {
        Name = "LDTC",
        Colour = 0x66ff66,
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
        Hardness = 0,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid | Props.NoCtypeDraw,
        CarriesTypeIn = 1U << FieldCtype,
        Update = Update,
        CtypeDraw = PowderElements.CtypeDrawVInCtype,
    };

    private const int FlagInvertFilter = 0x1;
    private const int FlagIgnoreEnergy = 0x2;
    private const int FlagNoCopyColor = 0x4;
    private const int FlagKeepSearching = 0x8;

    //NOTES:
    // ctype is used to store the target element, if any. (NONE is treated as a wildcard)
    // life is used for the amount of pixels to skip before starting the scan. Starts just in front of the LDTC if 0.
    // tmp is the number of particles that will be scanned before scanning stops. Unbounded if 0.
    // tmp2 is used for settings (binary flags). The flags are as follows:
    // 0x01: Inverts the CTYPE filter so that the element in ctype is the only thing that doesn't trigger LDTC, instead of the opposite.
    // 0x02: Ignore energy particles
    // 0x04: Ignore FILT (do not use color copying mode)
    // 0x08: Keep searching even after finding a particle

    /* Returns true for particles that activate the special FILT color copying mode */
    public static bool PhotDataType(int rt)
    {
        return rt == Pt.FILT || rt == Pt.PHOT || rt == Pt.BRAY || rt == Pt.BIZR || rt == Pt.BIZRG || rt == Pt.BIZRS;
    }

    /* Returns true for particles that start a ray search ("dtec" mode)
    */
    public static bool AcceptedConductor(PowderSimulation sim, int r)
    {
        var elements = sim.Elements;
        int rt = Typ(r);
        return (elements[rt].Properties & Props.Conducts) != 0 &&
            !(rt == Pt.WATR || rt == Pt.SLTW || rt == Pt.NTCT ||
            rt == Pt.PTCT || rt == Pt.INWR) &&
            sim.Parts[Id(r)].Life == 0;
    }

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int ctype = Typ(parts[i].Ctype), ctypeExtra = Id(parts[i].Ctype), detectLength = parts[i].Tmp, detectSpaces = parts[i].Tmp2;
        bool copyColor = (parts[i].Tmp2 & FlagNoCopyColor) == 0;
        bool ignoreEnergy = (parts[i].Tmp2 & FlagIgnoreEnergy) != 0;
        bool invertFilter = (parts[i].Tmp2 & FlagInvertFilter) != 0;
        bool keepSearching = (parts[i].Tmp2 & FlagKeepSearching) != 0;
        if (detectSpaces < 0)
            detectSpaces = parts[i].Tmp2 = 0;
        if (detectLength < 0)
            detectLength = parts[i].Tmp = 0;
        for (int rx = -1; rx <= 1; rx++)
        {
            for (int ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    bool boolMode = AcceptedConductor(sim, r);
                    bool filtMode = copyColor && Typ(r) == Pt.FILT;
                    if (!boolMode && !filtMode)
                        continue;

                    int maxRange = parts[i].Life + parts[i].Tmp;
                    int xStep = rx * -1, yStep = ry * -1;
                    int xCurrent = x + (xStep * (parts[i].Life + 1)), yCurrent = y + (yStep * (parts[i].Life + 1));
                    for (; parts[i].Tmp == 0 ||
                        (xStep * (xCurrent - x) <= maxRange &&
                        yStep * (yCurrent - y) <= maxRange);
                        xCurrent += xStep, yCurrent += yStep)
                    {
                        if (!(xCurrent >= 0 && yCurrent >= 0 && xCurrent < XRes && yCurrent < YRes))
                            break; // We're out of bounds! Oops!
                        int rr = pmap[yCurrent * XRes + xCurrent];
                        if (rr == 0 && !ignoreEnergy)
                            rr = sim.Photons[yCurrent * XRes + xCurrent];
                        if (rr == 0)
                            continue;

                        // If ctype isn't set (no type restriction), or ctype matches what we found
                        // Can use .tmp2 flag to invert this
                        bool matchesCtype = ctype == Typ(rr) && (ctype != Pt.LIFE || parts[Id(rr)].Ctype == ctypeExtra);
                        bool matchesFilter = ctype == 0 || ((invertFilter ? 1 : 0) ^ (matchesCtype ? 1 : 0)) != 0;
                        if (!matchesFilter)
                        {
                            if (keepSearching)
                                continue;
                            else
                                break;
                        }
                        // room for more conditions here.

                        if (boolMode)
                        {
                            parts[Id(r)].Life = 4;
                            parts[Id(r)].Ctype = Typ(r);
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SPRK);
                            break;
                        }

                        if (filtMode)
                        {
                            if (!PhotDataType(Typ(rr)))
                                continue;

                            int nx = x + rx, ny = y + ry;
                            int photonWl = Typ(rr) == Pt.FILT ?
                                Filt.GetWavelengths(ref parts[Id(rr)]) :
                                parts[Id(rr)].Ctype;
                            while (Typ(r) == Pt.FILT)
                            {
                                parts[Id(r)].Ctype = photonWl;
                                nx += rx;
                                ny += ry;
                                if (nx < 0 || ny < 0 || nx >= XRes || ny >= YRes)
                                    break;
                                r = pmap[ny * XRes + nx];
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
