// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FIRE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Fire
{
    public static PowderElement Define() => new()
    {
        Name = "FIRE",
        Colour = 0xFF1000,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.9f,
        AirDrag = 0.04f * Cfds,
        AirLoss = 0.97f,
        Loss = 0.20f,
        Collision = 0.0f,
        Gravity = -0.1f,
        Diffusion = 0.00f,
        HotAir = 0.001f * Cfds,
        Falldown = 1,
        Hardness = 1,
        Weight = 2,
        HeatConduct = 88,
        Properties = Props.Gas | Props.LifeDec | Props.LifeKill,
        CarriesTypeIn = 1U << FieldCtype,
        HighTemperature = 2773.0f,
        HighTemperatureTransition = Pt.PLSM,
        Update = Fire.Update,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Temp = RoomTemp + 400.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int t = parts[i].Type;
        switch (t)
        {
        case Pt.PLSM:
            if (parts[i].Life <= 1)
            {
                if (parts[i].Ctype == Pt.NBLE)
                {
                    //@ PLSM(NBLE) -> NBLE
                    sim.PartChangeType(i, x, y, Pt.NBLE);
                    parts[i].Life = 0;
                }
                else if ((parts[i].Tmp & 0x3) == 3)
                {
                    //@ PLSM + O2 + H2 -> WTRV(FIRE)
                    sim.PartChangeType(i, x, y, Pt.WTRV);
                    parts[i].Life = 0;
                    parts[i].Ctype = Pt.FIRE;
                }
            }
            break;
        case Pt.FIRE:
            if (parts[i].Life <= 1)
            {
                if ((parts[i].Tmp & 0x3) == 3)
                {
                    //@ FIRE + O2 + H2 -> WTRV(FIRE)
                    sim.PartChangeType(i, x, y, Pt.WTRV);
                    parts[i].Life = 0;
                    parts[i].Ctype = Pt.FIRE;
                }
                else if (parts[i].Temp < 625)
                {
                    //@ FIRE -> SMKE
                    sim.PartChangeType(i, x, y, Pt.SMKE);
                    parts[i].Life = sim.Random.Between(250, 269);
                }
            }
            break;
        case Pt.LAVA: {
            float pres = sim.Air.Pressure[y / Cell * XCells + x / Cell];
            if (parts[i].Ctype == Pt.ROCK)
            {
                if (pres <= -9)
                {
                    //@ LAVA(ROCK) -> LAVA(STNE)
                    parts[i].Ctype = Pt.STNE;
                    break;
                }

                if (pres >= 25 && sim.Random.Chance(1, 12500))
                {
                    if (pres <= 50)
                    {
                        //@ LAVA(ROCK) -> LAVA(BRMT/CNCT)
                        if (sim.Random.Chance(1, 2))
                            parts[i].Ctype = Pt.BRMT;
                        else
                            parts[i].Ctype = Pt.CNCT;
                    }
                    else if (pres <= 75)
                    {
                        //@ LAVA(ROCK) -> LAVA(GOLD/QRTZ)
                        if (pres >= 73 || sim.Random.Chance(1, 8))
                            parts[i].Ctype = Pt.GOLD;
                        else
                            parts[i].Ctype = Pt.QRTZ;
                    }
                    else if (pres <= 100 && parts[i].Temp >= 5000)
                    {
                        //@ LAVA(ROCK) -> LAVA(TTAN/IRON)
                        if (sim.Random.Chance(1, 5)) // 1 in 5 chance IRON to TTAN
                            parts[i].Ctype = Pt.TTAN;
                        else
                            parts[i].Ctype = Pt.IRON;
                    }
                    else if (parts[i].Temp >= 5000 && sim.Random.Chance(1, 5))
                    {
                        //@ LAVA(ROCK) -> LAVA(URAN/STNE/TUNG)
                        if (sim.Random.Chance(1, 5))
                            parts[i].Ctype = Pt.URAN;
                        else if (sim.Random.Chance(1, 5))
                            parts[i].Ctype = Pt.NONE;
                        else
                            parts[i].Ctype = Pt.TUNG;
                    }
                }
            }
            else if (parts[i].Ctype == Pt.GOLD && pres < -200.0f && parts[i].Temp > elements[Pt.PTNM].HighTemperature && sim.Random.Chance(1, 20000))
            {
                //@ LAVA(GOLD) -> LAVA(PTNM)
                parts[i].Ctype = Pt.PTNM;
                sim.Air.Pressure[y / Cell * XCells + x / Cell] += 2.0f;
            }
            else if ((parts[i].Ctype == Pt.STNE || parts[i].Ctype == 0) && pres >= 30.0f && (parts[i].Temp > elements[Pt.ROCK].HighTemperature || pres < elements[Pt.ROCK].HighPressure)) // Form ROCK with pressure, if it will stay molten or not immediately break
            {
                //@ LAVA -> LAVA(ROCK)
                parts[i].Tmp2 = sim.Random.Between(0, 10); // Provide tmp2 for color noise
                parts[i].Ctype = Pt.ROCK;
            }
            break;
        }
        default:
            break;
        }
        // Fire and plasma leave most elements alone. Skipping those is an addition to the original.
        var burns = sim.Burns;
        var onlyBurns = t is Pt.FIRE or Pt.PLSM;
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
                    if (onlyBurns && !burns[rt])
                        continue;

                    //THRM burning
                    if (rt == Pt.THRM && (t == Pt.FIRE || t == Pt.PLSM || t == Pt.LAVA))
                    {
                        //@ FIRE/PLSM/LAVA + THRM -> FIRE/PLSM/LAVA + LAVA(BMTL/THRM)
                        if (sim.Random.Chance(1, 500)) {
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.LAVA);
                            parts[Id(r)].Ctype = Pt.BMTL;
                            parts[Id(r)].Temp = 3500.0f;
                            sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell] += 50.0f;
                        } else {
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.LAVA);
                            parts[Id(r)].Life = 400;
                            parts[Id(r)].Ctype = Pt.THRM;
                            parts[Id(r)].Temp = 3500.0f;
                            parts[Id(r)].Tmp = 20;
                        }
                        continue;
                    }

                    if (rt == Pt.COAL || rt == Pt.BCOL)
                    {
                        if (t == Pt.FIRE || t == Pt.PLSM)
                        {
                            if (parts[Id(r)].Life > 100 && sim.Random.Chance(1, 500))
                            {
                                parts[Id(r)].Life = 99;
                            }
                        }
                        else if (t == Pt.LAVA)
                        {
                            //@ LAVA(IRON) + COAL/BCOL -> LAVA(METL)
                            if (parts[i].Ctype == Pt.IRON && sim.Random.Chance(1, 500))
                            {
                                parts[i].Ctype = Pt.METL;
                                sim.KillPart(Id(r));
                                continue;
                            }
                            //@ LAVA + COAL/BCOL -> LAVA(SLCN)
                            if ((parts[i].Ctype == Pt.STNE || parts[i].Ctype == Pt.NONE) && sim.Random.Chance(1, 60))
                            {
                                parts[i].Ctype = Pt.SLCN;
                                sim.KillPart(Id(r));
                                continue;
                            }
                        }
                    }

                    if (t == Pt.LAVA)
                    {
                        //@ LAVA(QRTZ) + LAVA(CLST) -> 2xLAVA(CRMC)
                        if (parts[i].Ctype == Pt.QRTZ && rt == Pt.LAVA && parts[Id(r)].Ctype == Pt.CLST)
                        {
                            float pres = Max(sim.Air.Pressure[y / Cell * XCells + x / Cell] * 10.0f, 0.0f);
                            if (parts[i].Temp >= pres + elements[Pt.CRMC].HighTemperature + 50.0f)
                            {
                                parts[i].Ctype = Pt.CRMC;
                                parts[Id(r)].Ctype = Pt.CRMC;
                            }
                        }
                        else if (rt == Pt.O2 && parts[i].Ctype == Pt.SLCN)
                        {
                            //@ LAVA(SLCN) + O2 -> LAVA(SAND/CLST/PQRT/STNE)
                            switch (sim.Random.Between(0, 2))
                            {
                            case 0:
                                parts[i].Ctype = Pt.SAND;
                                break;

                            case 1:
                                parts[i].Ctype = Pt.CLST;
                                // avoid creating CRMC.
                                if (parts[i].Temp >= elements[Pt.PQRT].HighTemperature * 3)
                                {
                                    parts[i].Ctype = Pt.PQRT;
                                }
                                break;

                            case 2:
                                parts[i].Ctype = Pt.STNE;
                                break;
                            }
                            parts[i].Tmp = 0;
                            sim.KillPart(Id(r));
                            continue;
                        }
                        else if (rt == Pt.LAVA && (parts[Id(r)].Ctype == Pt.METL || parts[Id(r)].Ctype == Pt.BMTL) && parts[i].Ctype == Pt.SLCN)
                        {
                            //@ LAVA(SLCN) + LAVA(METL/BMTL) -> LAVA(NSCN) + LAVA(PSCN)
                            parts[i].Tmp = 0;
                            parts[i].Ctype = Pt.NSCN;
                            parts[Id(r)].Ctype = Pt.PSCN;
                        }
                        else if (parts[i].Ctype == Pt.SLCN && rt == Pt.LAVA && parts[Id(r)].Ctype == Pt.SALT)
                        {
                            //@ LAVA(SLCN) + LAVA(SALT) -> LAVA(LITH)
                            if (parts[i].Temp > elements[Pt.LITH].HighTemperature && sim.Random.Chance(1, 1000))
                            {
                                parts[i].Ctype = Pt.LITH;
                                parts[i].Tmp = 0;
                                parts[i].Tmp2 = 0;
                                parts[i].Life = 0;

                                sim.KillPart(Id(r));
                                continue;
                            }
                        }
                        else if (rt == Pt.HEAC && parts[i].Ctype == Pt.HEAC)
                        {
                            if (parts[Id(r)].Temp > elements[Pt.HEAC].HighTemperature)
                            {
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.LAVA);
                                parts[Id(r)].Ctype = Pt.HEAC;
                            }
                        }
                        else if (parts[i].Ctype == Pt.ROCK && rt == Pt.LAVA && parts[Id(r)].Ctype == Pt.GOLD && parts[Id(r)].Tmp == 0 &&
                            sim.Air.Pressure[y / Cell * XCells + x / Cell] >= 50 && sim.Random.Chance(1, 10000)) // Produce GOLD veins/clusters
                        {
                            //@ LAVA(ROCK) + LAVA(GOLD) -> 2xLAVA(GOLD)
                            parts[i].Ctype = Pt.GOLD;
                            if (rx > 1 || rx < -1) // Trend veins vertical
                                parts[i].Tmp = 1;
                        }
                        else if (parts[i].Ctype == Pt.SALT && rt == Pt.GLAS && parts[Id(r)].Life < 234 * 120)
                        {
                            parts[Id(r)].Life++;
                        }
                    }

                    if ((surroundSpace != 0 || elements[rt].Explosive != 0) &&
                        elements[rt].Flammable != 0 && sim.Random.Chance((int) (elements[rt].Flammable + (sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell] * 10.0f)), 1000) &&
                        //exceptions, t is the thing causing the spark and rt is what's burning
                        (t != Pt.SPRK || (rt != Pt.RBDM && rt != Pt.LRBD && rt != Pt.INSL)) &&
                        (t != Pt.PHOT || rt != Pt.INSL) &&
                        (rt != Pt.SPNG || parts[Id(r)].Life == 0))
                    {
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.FIRE);
                        parts[Id(r)].Temp = Restrict(elements[Pt.FIRE].Default.Temp + (elements[rt].Flammable / 2), MinTemp, MaxTemp);
                        parts[Id(r)].Life = sim.Random.Between(180, 259);
                        parts[Id(r)].Tmp = parts[Id(r)].Ctype = 0;
                        if (elements[rt].Explosive != 0)
                            sim.Air.Pressure[y / Cell * XCells + x / Cell] += 0.25f * Cfds;
                    }
                }
            }
        }
        if (sim.Legacy && t != Pt.SPRK) // SPRK has no legacy reactions
            UpdateLegacy(sim, i, x, y, surroundSpace, nt);
        return false;
    }

    public static bool UpdateLegacy(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int t = parts[i].Type;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (sim.Walls[(y + ry) / Cell * XCells + (x + rx) / Cell] != 0 && sim.Walls[(y + ry) / Cell * XCells + (x + rx) / Cell] != PowderWall.Stream)
                        continue;
                    var rt = Typ(r);

                    var lpv = (int) sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell];
                    if (lpv < 1) lpv = 1;
                    if (elements[rt].Meltable != 0 &&
                            ((rt != Pt.RBDM && rt != Pt.LRBD) || t != Pt.SPRK)
                            && ((t != Pt.FIRE && t != Pt.PLSM) || (rt != Pt.METL && rt != Pt.IRON && rt != Pt.ETRD && rt != Pt.PSCN && rt != Pt.NSCN && rt != Pt.NTCT && rt != Pt.PTCT && rt != Pt.BMTL && rt != Pt.BRMT && rt != Pt.SALT && rt != Pt.INWR))
                            && sim.Random.Chance(elements[rt].Meltable * lpv, 1000))
                    {
                        if (t != Pt.LAVA || parts[i].Life > 0)
                        {
                            if (rt == Pt.BRMT)
                                parts[Id(r)].Ctype = Pt.BMTL;
                            else if (rt == Pt.SAND)
                                parts[Id(r)].Ctype = Pt.GLAS;
                            else
                                parts[Id(r)].Ctype = rt;
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.LAVA);
                            parts[Id(r)].Life = sim.Random.Between(240, 359);
                        }
                        else
                        {
                            sim.PartChangeType(i, x, y, parts[i].Ctype != 0 ? parts[i].Ctype : Pt.STNE);
                            parts[i].Life = 0;
                            parts[i].Ctype = Pt.NONE;
                            return true;
                        }
                    }
                    if (rt == Pt.ICEI || rt == Pt.SNOW)
                    {
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.WATR);
                        if (t == Pt.FIRE)
                        {
                            sim.KillPart(i);
                            return true;
                        }
                        if (t == Pt.LAVA)
                        {
                            parts[i].Life = 0;
                            sim.PartChangeType(i, x, y, Pt.STNE);
                        }
                    }
                    if (rt == Pt.WATR || rt == Pt.DSTW || rt == Pt.SLTW)
                    {
                        sim.KillPart(Id(r));
                        if (t == Pt.FIRE)
                        {
                            sim.KillPart(i);
                            return true;
                        }
                        if (t == Pt.LAVA)
                        {
                            sim.PartChangeType(i, x, y, parts[i].Ctype != 0 ? parts[i].Ctype : Pt.STNE);
                            parts[i].Life = 0;
                            parts[i].Ctype = Pt.NONE;
                        }
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        Rgb color = PowderRenderer.FlameAt(cpart.Life);
        look.Red = color.Red;
        look.Green = color.Green;
        look.Blue = color.Blue;

        look.FireAlpha = 255;
        look.FireRed = look.Red;
        look.FireGreen = look.Green;
        look.FireBlue = look.Blue;

        look.Mode = PixelMode.None; //Clear default, don't draw pixel
        look.Mode |= PixelMode.FireAdd;
        //Returning 0 means dynamic, do not cache
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Life = sim.Random.Between(120, 169);
    }
}
