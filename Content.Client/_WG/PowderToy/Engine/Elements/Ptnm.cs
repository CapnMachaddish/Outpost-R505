// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PTNM.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Ptnm
{
    public static PowderElement Define() => new()
    {
        Name = "PTNM",
        Colour = 0xD5E0EB,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Meltable = 1,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.Conducts | Props.LifeDec | Props.HotGlow | Props.SparkSettle,
        HighTemperature = 1768.0f + 273.15f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
    };

    private static readonly int[] CheckCoordsY = { 0, 0, -4, 4 };

    private static readonly int[] CheckCoordsX = { -4, 4, 0, 0 };

    public static void WtrvReactions(int wtrv1_id, PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        for (int rx = -1; rx <= 1; rx++)
        {
            for (int ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0 || Id(r) == wtrv1_id)
                        continue;
                    int rt = Typ(r);

                    //@ PTNM + WTRV + BCOL -> PTNM + OIL
                    if (rt == Pt.BCOL && parts[Id(r)].Temp > 200.0f + 273.15f && parts[wtrv1_id].Temp > 200.0f + 273.15f && sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell] > 7.0f)
                    {
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.OIL);
                        sim.KillPart(wtrv1_id);
                        return;
                    }
                }
            }
        }
    }

    public static void HygnReactions(int hygn1_id, PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        for (int rx = -1; rx <= 1; rx++)
        {
            for (int ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0 || Id(r) == hygn1_id)
                        continue;
                    int rt = Typ(r);

                    //@ PTNM + H2 + DESL -> PTNM + OIL + WATR
                    if (rt == Pt.DESL)
                    {
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.WATR);
                        sim.PartChangeType(hygn1_id, (int) (parts[hygn1_id].X + 0.5f), (int) (parts[hygn1_id].Y + 0.5f), Pt.OIL);
                        return;
                    }

                    //@ PTNM + H2 + O2 -> PTNM + 2xDSTW
                    if (rt == Pt.O2 && parts[i].Life == 0)
                    {
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.DSTW);
                        sim.PartChangeType(hygn1_id, (int) (parts[hygn1_id].X + 0.5f), (int) (parts[hygn1_id].Y + 0.5f), Pt.DSTW);
                        parts[Id(r)].Temp += 5.0f;
                        parts[hygn1_id].Temp += 5.0f;

                        parts[i].Ctype = Pt.PTNM;
                        parts[i].Life = 4;
                        sim.PartChangeType(i, x, y, Pt.SPRK);
                        return;
                    }

                    // Cold fusion: 2 hydrogen > 500 C has a chance to fuse
                    if (rt == Pt.H2 && sim.Random.Chance(1, 1000) && parts[Id(r)].Temp > 500.0f + 273.15f && parts[hygn1_id].Temp > 500.0f + 273.15f)
                    {
                        //@ PTNM + 2xH2 -> PTNM + NBLE + NEUT + PHOT + maybe ELEC
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.NBLE);
                        sim.PartChangeType(hygn1_id, (int) (parts[hygn1_id].X + 0.5f), (int) (parts[hygn1_id].Y + 0.5f), Pt.NEUT);

                        parts[Id(r)].Temp += 1000.0f;
                        parts[hygn1_id].Temp += 1000.0f;
                        sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell] += 10.0f;

                        int j = sim.CreatePart(-3, x + rx, y + ry, Pt.PHOT);
                        if (j > -1)
                        {
                            parts[j].Ctype = 0x7C0000;
                            parts[j].Temp = parts[Id(r)].Temp;
                            parts[j].Tmp = 0x1;
                        }
                        if (sim.Random.Chance(1, 10))
                        {
                            int j2 = sim.CreatePart(-3, x + rx, y + ry, Pt.ELEC);
                            if (j2 > -1)
                                parts[j2].Temp = parts[Id(r)].Temp;
                        }
                        return;
                    }
                }
            }
        }
    }

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int hygn1_id = -1; // Id of a hydrogen particle for hydrogen multi-particle reactions
        int wtrv1_id = -1; // same but wtrv

        // Fast conduction (like GOLD)
        if (parts[i].Life == 0)
        {
            for (int j = 0; j < 4; j++)
            {
                int rx = CheckCoordsX[j];
                int ry = CheckCoordsY[j];
                int r = pmap[(y + ry) * XRes + x + rx];
                if (r != 0 && Typ(r) == Pt.SPRK && parts[Id(r)].Life != 0 && parts[Id(r)].Life < 4)
                {
                    sim.PartChangeType(i, x, y, Pt.SPRK);
                    parts[i].Life = 4;
                    parts[i].Ctype = Pt.PTNM;
                }
            }
        }

        // Single element reactions
        for (int rx = -1; rx <= 1; rx++)
        {
            for (int ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    int r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    int rt = Typ(r);

                    if (rt == Pt.H2 && hygn1_id < 0)
                        hygn1_id = Id(r);

                    if (rt == Pt.WTRV && wtrv1_id < 0)
                        wtrv1_id = Id(r);

                    // These reactions will occur instantly in contact with PTNM
                    // --------------------------------------------------------

                    // Shield instantly grows (even without SPRK)
                    if (parts[Id(r)].Life == 0 && (rt == Pt.SHLD1 || rt == Pt.SHLD2 || rt == Pt.SHLD3))
                    {
                        int next = Pt.SHLD1;
                        switch (rt)
                        {
                        case Pt.SHLD1: next = Pt.SHLD2; break;
                        case Pt.SHLD2: next = Pt.SHLD3; break;
                        case Pt.SHLD3: next = Pt.SHLD4; break;
                        }
                        sim.PartChangeType(Id(r), x + rx, y + ry, next);
                        parts[Id(r)].Life = 7;
                        continue;
                    }

                    //@ PTNM + ISZS/ISOZ -> PTNM + PLUT + PHOT
                    if (rt == Pt.ISZS || rt == Pt.ISOZ)
                    {
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.PLUT);
                        sim.CreatePart(-3, x + rx, y + ry, Pt.PHOT);
                        continue;
                    }

                    // These reactions are dependent on temperature
                    // Probability goes quadratically from 0% / frame to 100% / frame from 0 C to 1500 C
                    // --------------------------------------------------------
                    float prob = Min(1.0f, parts[i].Temp / (273.15f + 1500.0f));
                    prob *= prob;

                    if (sim.Random.Uniform01() <= prob)
                    {
                        switch (rt)
                        {
                        case Pt.GAS: // GAS + > 2 pressure + >= 200 C -> INSL
                            if (parts[Id(r)].Temp >= 200.0f + 273.15f && sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell] > 2.0f)
                            {
                                //@ PTNM + GAS -> PTNM + INSL
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.INSL);
                                parts[i].Temp += 60.0f; // Other part is INSL, adding temp is useless
                            }
                            break;

                        case Pt.BREC: // BREL + > 1000 C + > 50 pressure -> EXOT
                            if (parts[Id(r)].Temp > 1000.0f + 273.15f && sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell] > 50.0f)
                            {
                                //@ PTNM + BREC -> PTNM + EXOT
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.EXOT);
                                parts[Id(r)].Temp -= 30.0f;
                                parts[i].Temp -= 30.0f;
                            }
                            break;

                        case Pt.SMKE: //@ PTNM + SMKE -> PTNM + CO2
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.CO2);
                            break;

                        case Pt.RSST: //@ PTNM + RSST -> PTNM + BIZR
                            sim.CreatePart(Id(r), x + rx, y + ry, Pt.BIZR);
                            break;
                        }
                    }
                }
            }
        }

        // Hydrogen reactions
        if (hygn1_id >= 0)
        {
            HygnReactions(hygn1_id, sim, i, x, y, surroundSpace, nt);
        }

        // WTRV reactions
        if (wtrv1_id >= 0)
        {
            WtrvReactions(wtrv1_id, sim, i, x, y, surroundSpace, nt);
        }

        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Tmp != 0)
            look.Mode |= PixelMode.Flare;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        if (sim.Random.Chance(1, 15))
            sim.Parts[i].Tmp = 1;
    }
}
