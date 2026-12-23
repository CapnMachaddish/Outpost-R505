// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/DRAY.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Dray
{
    public static PowderElement Define() => new()
    {
        Name = "DRAY",
        Colour = 0xFFAA22,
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
        CtypeDraw = PowderElements.CtypeDrawVInCtype,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int ctype = Typ(parts[i].Ctype), ctypeExtra = Id(parts[i].Ctype), copyLength = parts[i].Tmp, copySpaces = parts[i].Tmp2;
        if (copySpaces < 0)
            copySpaces = parts[i].Tmp2 = 0;
        if (copyLength < 0)
            copyLength = parts[i].Tmp = 0;
        else if (copyLength > 0)
            copySpaces++; //strange hack

        for (int rx = -1; rx <= 1; rx++)
        {
            for (int ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (Typ(r) == Pt.SPRK && parts[Id(r)].Life == 3) //spark found, start creating
                    {
                        bool overwrite = parts[Id(r)].Ctype == Pt.PSCN;
                        int partsRemaining = copyLength, xCopyTo = -1, yCopyTo = -1; //positions where the line will start being copied at
                        int localCopyLength = copyLength;

                        if (parts[Id(r)].Ctype == Pt.INWR && rx != 0 && ry != 0) // INWR doesn't spark from diagonals
                            continue;

                        //figure out where the copying will start/end
                        bool foundParticle = false;
                        bool isEnergy = false;
                        for (int xStep = rx * -1, yStep = ry * -1, xCurrent = x + xStep, yCurrent = y + yStep; ; xCurrent += xStep, yCurrent += yStep)
                        {
                            // Out of bounds, stop looking and don't copy anything
                            if (!InBounds(xCurrent, yCurrent))
                                break;
                            int rr;
                            // haven't found a particle yet, keep looking for one
                            // the first particle it sees decides whether it will copy energy particles or not
                            if (!foundParticle)
                            {
                                rr = pmap[yCurrent * XRes + xCurrent];
                                if (rr == 0)
                                {
                                    rr = sim.Photons[yCurrent * XRes + xCurrent];
                                    if (rr != 0)
                                        foundParticle = isEnergy = true;
                                }
                                else
                                    foundParticle = true;
                            }
                            // now that it knows what kind of particle it is copying, do some extra stuff here so we can determine when to stop
                            if ((ctype != 0 && (elements[ctype].Properties & Props.Energy) != 0) || isEnergy)
                                rr = sim.Photons[yCurrent * XRes + xCurrent];
                            else
                                rr = pmap[yCurrent * XRes + xCurrent];

                            // Checks for when to stop:
                            // 1: if .tmp isn't set, and the element in this spot is the ctype, then stop
                            // 2: if .tmp is set, stop when the length limit reaches 0
                            if ((localCopyLength == 0 && Typ(rr) == ctype && (ctype != Pt.LIFE || parts[Id(rr)].Ctype == ctypeExtra))
                                    || (--partsRemaining) == 0)
                            {
                                localCopyLength -= partsRemaining;
                                xCopyTo = xCurrent + xStep * copySpaces;
                                yCopyTo = yCurrent + yStep * copySpaces;
                                break;
                            }
                        }

                        // now, actually copy the particles
                        partsRemaining = localCopyLength + 1;
                        int type, p;
                        for (int xStep = rx * -1, yStep = ry * -1, xCurrent = x + xStep, yCurrent = y + yStep; InBounds(xCopyTo, yCopyTo) && (--partsRemaining) != 0; xCurrent += xStep, yCurrent += yStep, xCopyTo += xStep, yCopyTo += yStep)
                        {
                            // get particle to copy
                            if (isEnergy)
                                type = Typ(sim.Photons[yCurrent * XRes + xCurrent]);
                            else
                                type = Typ(pmap[yCurrent * XRes + xCurrent]);

                            // if sparked by PSCN, overwrite whatever is in the target location, instead of just ignoring it
                            if (overwrite)
                            {
                                if (isEnergy)
                                {
                                    if (sim.Photons[yCopyTo * XRes + xCopyTo] != 0)
                                        sim.KillPart(Id(sim.Photons[yCopyTo * XRes + xCopyTo]));
                                }
                                else
                                {
                                    if (pmap[yCopyTo * XRes + xCopyTo] != 0)
                                        sim.KillPart(Id(pmap[yCopyTo * XRes + xCopyTo]));
                                }
                            }
                            if (type == Pt.SPRK) // spark hack
                                p = sim.CreatePart(-1, xCopyTo, yCopyTo, Pt.METL);
                            else if (type == Pt.STKM || type == Pt.STKM2)
                                continue; // do not try to copy these non-copyable particles
                            else if (type != 0)
                                p = sim.CreatePart(-1, xCopyTo, yCopyTo, type);
                            else
                                continue;

                            // if new particle was created successfully
                            if (p >= 0)
                            {
                                if (type == Pt.SPRK) // spark hack
                                    sim.PartChangeType(p, xCopyTo, yCopyTo, Pt.SPRK);

                                if (isEnergy)
                                    parts[p] = parts[Id(sim.Photons[yCurrent * XRes + xCurrent])];
                                else if (type != Pt.FIGH)
                                    parts[p] = parts[Id(pmap[yCurrent * XRes + xCurrent])];
                                else
                                {
                                    // FIGH needs special rules
                                    ref var other = ref parts[Id(pmap[yCurrent * XRes + xCurrent])];

                                    // need to keep .tmp consistent: it points to fighter metadata
                                    var old_tmp = parts[p].Tmp;
                                    parts[p] = other;
                                    parts[p].Tmp = old_tmp;

                                    // Update the new fighter's metadata
                                    // Do not attempt to copy kinematics of legs - overwritten next frame anyway
                                    if (other.Tmp >= 0 && other.Tmp < MaxFighters)
                                    {
                                        Stickman source_pst = sim.Fighters[other.Tmp];
                                        Stickman this_pst = sim.Fighters[Figh.Slot(old_tmp)];
                                        this_pst.RocketBoots = source_pst.RocketBoots;
                                        this_pst.Fan = source_pst.Fan;
                                        this_pst.Elem = source_pst.Elem;
                                    }
                                }

                                parts[p].X = (float) xCopyTo;
                                parts[p].Y = (float) yCopyTo;
                            }
                        }
                    }
                }
            }
        }
        return false;
    }
}
