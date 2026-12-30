// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SPRK.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Sprk
{
    public static PowderElement Define() => new()
    {
        Name = "SPRK",
        Colour = 0xFFFF80,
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
        HotAir = 0.001f * Cfds,
        Hardness = 1,
        PhotonReflectWavelengths = 0x00000000,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.LifeDec,
        CarriesTypeIn = 1U << FieldCtype,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int ct = parts[i].Ctype;
        Fire.Update(sim, i, x, y, surroundSpace, nt);

        if (parts[i].Life <= 0)
        {
            if (ct == Pt.WATR || ct == Pt.SLTW || ct == Pt.PSCN || ct == Pt.NSCN || ct == Pt.ETRD || ct == Pt.INWR)
                parts[i].Temp = RoomTemp + 273.15f;
            if (ct <= 0 || ct >= ElementCount || !elements[parts[i].Ctype].Enabled)
                ct = Pt.METL;
            parts[i].Ctype = Pt.NONE;
            parts[i].Life = 4;
            if (ct == Pt.WATR)
                parts[i].Life = 64;
            else if (ct == Pt.SLTW)
                parts[i].Life = 54;
            else if (ct == Pt.SWCH)
                parts[i].Life = 14;
            else if (ct == Pt.RSST) //RSST disappears at the end of its spark cycle
            {
                sim.KillPart(i);
                return true;
            }

            if (sim.PartChangeType(i, x, y, ct))
                return true;
            return false;
        }
        //Some functions of SPRK based on ctype (what it is on)
        switch (ct)
        {
        case Pt.SPRK:
            sim.KillPart(i);
            return true;
        case Pt.NTCT:
        case Pt.PTCT:
            Ntct.Update(sim, i, x, y, surroundSpace, nt);
            break;
        case Pt.ETRD:
            if (parts[i].Life == 1)
            {
                var nearp = Etrd.NearestSparkablePart(sim, i);
                if (nearp == -1)
                    break;
                var pavg = sim.PartsAvg(i, nearp, Pt.INSL);
                if (pavg != Pt.INSL && pavg != Pt.RSSS)
                {
                    //@ ETRD -> ETRD + PLSM
                    sim.CreateLine(x, y, (int) (parts[nearp].X + 0.5f), (int) (parts[nearp].Y + 0.5f), Pt.PLSM);
                    parts[i].Life = 20;
                    sim.PartChangeType(i, x, y, ct);
                    ct = parts[i].Ctype = Pt.NONE;
                    sim.PartChangeType(nearp, (int) (parts[nearp].X + 0.5f), (int) (parts[nearp].Y + 0.5f), Pt.SPRK);
                    parts[nearp].Life = 9;
                    parts[nearp].Ctype = Pt.ETRD;
                }
            }
            break;
        case Pt.NBLE:
            if (parts[i].Life <= 1 && (parts[i].Tmp & 0x1) == 0)
            {
                //@ NBLE -> PLSM(NBLE)
                parts[i].Life = sim.Random.Between(50, 199);
                sim.PartChangeType(i, x, y, Pt.PLSM);
                parts[i].Ctype = Pt.NBLE;
                if (parts[i].Temp > 5273.15)
                    parts[i].Tmp |= 0x4;
                parts[i].Temp = 3500;
                sim.Air.Pressure[y / Cell * XCells + x / Cell] += 1;
            }
            break;
        case Pt.TESC:
            if (parts[i].Tmp > 300)
                parts[i].Tmp = 300;
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r != 0)
                            continue;
                        if (parts[i].Tmp > 4 && sim.Random.Chance(1, (uint) (parts[i].Tmp * parts[i].Tmp / 20 + 6)))
                        {
                            //@ TESC -> TESC + LIGH
                            int p = sim.CreatePart(-1, x + rx * 2, y + ry * 2, Pt.LIGH);
                            if (p != -1)
                            {
                                parts[p].Life = sim.Random.Between(0, 2 + parts[i].Tmp / 15) + parts[i].Tmp / 7;
                                if (parts[i].Life > 60)
                                    parts[i].Life = 60;
                                parts[p].Temp = (float) (parts[p].Life * parts[i].Tmp / 2.5);
                                parts[p].Tmp2 = 1;
                                parts[p].Tmp = (int) (Math.Atan2(-ry, (float) rx) * 360 / MathF.PI);
                                parts[p].Dcolour = parts[i].Dcolour;
                                parts[i].Temp = Restrict(parts[i].Temp - (parts[i].Tmp * 2 + parts[i].Temp / 5), MinTemp, MaxTemp); // slight self-cooling
                                if (Math.Abs(sim.Air.Pressure[y / Cell * XCells + x / Cell]) != 0.0f)
                                {
                                    if (Math.Abs(sim.Air.Pressure[y / Cell * XCells + x / Cell]) <= 0.5f)
                                        sim.Air.Pressure[y / Cell * XCells + x / Cell] = 0;
                                    else
                                        sim.Air.Pressure[y / Cell * XCells + x / Cell] = (float) (sim.Air.Pressure[y / Cell * XCells + x / Cell] - ((sim.Air.Pressure[y / Cell * XCells + x / Cell] > 0) ? 0.5 : -0.5));
                                }
                            }
                        }
                    }
                }
            }
            break;
        case Pt.IRON:
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if (Typ(r) == Pt.DSTW || Typ(r) == Pt.SLTW || Typ(r) == Pt.WATR)
                        {
                            int rndstore = (int) (sim.Random.Gen() % 100);
                            //@ IRON + DSTW/SLTW/WATR -> IRON + O2/H2
                            if (rndstore == 0)
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.O2);
                            else if (3 > rndstore)
                                sim.PartChangeType(Id(r), x + rx, y + ry, Pt.H2);
                        }
                    }
                }
            }
            break;
        case Pt.TUNG:
            if (parts[i].Temp < 3595.0) {
                parts[i].Temp += sim.Random.Between(-4, 15);
            }
            goto default;
        default:
            break;
        }
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    var receiver = Typ(r);
                    var sender = ct;
                    var pavg = sim.PartsAvg(Id(r), i, Pt.INSL);
                    //receiver is the element SPRK is trying to conduct to
                    //sender is the element the SPRK is on
                    //First, some checks usually for (de)activation of elements
                    switch (receiver)
                    {
                    case Pt.SWCH:
                        if (pavg != Pt.INSL && pavg != Pt.RSSS && parts[i].Life < 4)
                        {
                            if (sender == Pt.PSCN && parts[Id(r)].Life < 10) {
                                parts[Id(r)].Life = 10;
                            }
                            else if (sender == Pt.NSCN)
                            {
                                parts[Id(r)].Ctype = Pt.NONE;
                                parts[Id(r)].Life = 9;
                            }
                        }
                        break;
                    case Pt.SPRK:
                        if (pavg != Pt.INSL && pavg != Pt.RSSS && parts[i].Life < 4)
                        {
                            if (parts[Id(r)].Ctype == Pt.SWCH)
                            {
                                if (sender == Pt.NSCN)
                                {
                                    sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SWCH);
                                    parts[Id(r)].Ctype = Pt.NONE;
                                    parts[Id(r)].Life = 9;
                                }
                            }
                            else if (parts[Id(r)].Ctype == Pt.NTCT || parts[Id(r)].Ctype == Pt.PTCT)
                                if (sender == Pt.METL)
                                {
                                    parts[Id(r)].Temp = 473.0f;
                                }
                        }
                        continue;
                    case Pt.PUMP: case Pt.GPMP: case Pt.HSWC: case Pt.PBCN:
                        if (parts[i].Life < 4)// PROP_PTOGGLE, Maybe? We seem to use 2 different methods for handling actived elements, this one seems better. Yes, use this one for new elements, PCLN is different for compatibility with existing saves
                        {
                            if (sender == Pt.PSCN) parts[Id(r)].Life = 10;
                            else if (sender == Pt.NSCN && parts[Id(r)].Life >= 10) parts[Id(r)].Life = 9;
                        }
                        continue;
                    case Pt.LCRY:
                        if (Abs(rx) < 2 && Abs(ry) < 2 && parts[i].Life < 4)
                        {
                            if (sender == Pt.PSCN && parts[Id(r)].Tmp == 0) parts[Id(r)].Tmp = 2;
                            else if (sender == Pt.NSCN && parts[Id(r)].Tmp == 3) parts[Id(r)].Tmp = 1;
                        }
                        continue;
                    case Pt.PPIP:
                        if (parts[i].Life == 3 && pavg != Pt.INSL && pavg != Pt.RSSS)
                        {
                            if (sender == Pt.NSCN || sender == Pt.PSCN || sender == Pt.INST)
                                Ppip.FloodTrigger(sim, x + rx, y + ry, sender);
                        }
                        continue;
                    case Pt.NTCT: case Pt.PTCT: case Pt.INWR:
                        if (sender == Pt.METL && pavg != Pt.INSL && pavg != Pt.RSSS && parts[i].Life < 4)
                        {
                            parts[Id(r)].Temp = 473.0f;
                            if (receiver == Pt.NTCT || receiver == Pt.PTCT)
                                continue;
                        }
                        break;
                    case Pt.EMP:
                        if (parts[Id(r)].Life == 0 && parts[i].Life > 0 && parts[i].Life < 4)
                        {
                            sim.EmpTriggerCount++;
                            sim.EmpDecor += 3;
                            if (sim.EmpDecor > 40)
                                sim.EmpDecor = 40;
                            parts[Id(r)].Life = 220;
                        }
                        continue;
                    }

                    if (pavg == Pt.INSL || pavg == Pt.RSSS) continue; //Insulation blocks everything past here
                    if (!((elements[receiver].Properties & Props.Conducts) != 0 || receiver == Pt.INST || receiver == Pt.QRTZ)) continue; //Stop non-conducting receivers, allow INST and QRTZ as special cases
                    if (Abs(rx) + Abs(ry) >= 4 && sender != Pt.SWCH && receiver != Pt.SWCH) continue; //Only switch conducts really far

                    bool TryConduct()
                    {
                        if (receiver == sender && receiver != Pt.INST && receiver != Pt.QRTZ) return true; //Everything conducts to itself, except INST.

                        //Sender cases, where elements can have specific outputs
                        switch (sender)
                        {
                        case Pt.INST:
                            if (receiver == Pt.NSCN)
                                return true;
                            return false;
                        case Pt.SWCH:
                            if (receiver == Pt.PSCN || receiver == Pt.NSCN || receiver == Pt.WATR || receiver == Pt.SLTW || receiver == Pt.NTCT || receiver == Pt.PTCT || receiver == Pt.INWR)
                                return false;
                            break;
                        case Pt.ETRD:
                            if (receiver == Pt.METL || receiver == Pt.BMTL || receiver == Pt.BRMT || receiver == Pt.LRBD || receiver == Pt.RBDM || receiver == Pt.PSCN || receiver == Pt.NSCN)
                                return true;
                            return false;
                        case Pt.NTCT:
                            if (receiver == Pt.PSCN || (receiver == Pt.NSCN && parts[i].Temp > 373.0f))
                                return true;
                            return false;
                        case Pt.PTCT:
                            if (receiver == Pt.PSCN || (receiver == Pt.NSCN && parts[i].Temp < 373.0f))
                                return true;
                            return false;
                        case Pt.INWR:
                            if (receiver == Pt.NSCN || receiver == Pt.PSCN)
                                return true;
                            return false;
                        default:
                            break;
                        }
                        //Receiving cases, where elements can have specific inputs
                        switch (receiver)
                        {
                        case Pt.QRTZ:
                            if ((sender == Pt.NSCN || sender == Pt.METL || sender == Pt.PSCN || sender == Pt.QRTZ) && (parts[Id(r)].Temp < 173.15 || sim.Air.Pressure[(y + ry) / Cell * XCells + (x + rx) / Cell] > 8))
                                return true;
                            return false;
                        case Pt.NTCT:
                            if (sender == Pt.NSCN || (sender == Pt.PSCN && parts[Id(r)].Temp > 373.0f))
                                return true;
                            return false;
                        case Pt.PTCT:
                            if (sender == Pt.NSCN || (sender == Pt.PSCN && parts[Id(r)].Temp < 373.0f))
                                return true;
                            return false;
                        case Pt.INWR:
                            if (sender == Pt.NSCN || sender == Pt.PSCN)
                                return true;
                            return false;
                        case Pt.INST:
                            if (sender == Pt.PSCN)
                                return true;
                            return false;
                        case Pt.NBLE:
                            if ((parts[i].Tmp & 0x1) == 0)
                                return true;
                            return false;
                        case Pt.PSCN:
                            if (sender != Pt.NSCN)
                                return true;
                            return false;
                        default:
                            break;
                        }
                        return true;
                    }

                    if (!TryConduct())
                    {
                        continue;
                    }
                    //Yay, passed normal conduction rules, check a few last things and change receiver to spark
                    if (receiver == Pt.WATR || receiver == Pt.SLTW) {
                        if (parts[Id(r)].Life == 0 && parts[i].Life < 3)
                        {
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SPRK);
                            if (receiver == Pt.WATR) parts[Id(r)].Life = 6;
                            else parts[Id(r)].Life = 5;
                            parts[Id(r)].Ctype = receiver;
                        }
                    }
                    else if (receiver == Pt.INST) {
                        if (parts[Id(r)].Life == 0 && parts[i].Life < 4)
                        {
                            sim.FloodINST(x + rx, y + ry);//spark the wire
                        }
                    }
                    else if (receiver == Pt.RSST) {
                        if (parts[Id(r)].Life == 0 && parts[i].Life < 4)
                        {
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SPRK);
                            parts[Id(r)].Life = 5;
                            parts[Id(r)].Ctype = receiver;
                        }
                    }
                    else if (parts[Id(r)].Life == 0 && parts[i].Life < 4) {
                        parts[Id(r)].Life = 4;
                        parts[Id(r)].Ctype = receiver;
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SPRK);
                        if (parts[Id(r)].Temp + 10.0f < 673.0f && !sim.Legacy && (receiver == Pt.METL || receiver == Pt.BMTL || receiver == Pt.BRMT || receiver == Pt.PSCN || receiver == Pt.NSCN || receiver == Pt.ETRD || receiver == Pt.NBLE || receiver == Pt.IRON))
                            parts[Id(r)].Temp = parts[Id(r)].Temp + 10.0f;
                    }
                    else if (parts[Id(r)].Life == 0 && sender == Pt.ETRD && parts[i].Life == 5) //ETRD is odd and conducts to others only at life 5, this could probably be somewhere else
                    {
                        sim.PartChangeType(i, x, y, sender);
                        parts[i].Ctype = Pt.NONE;
                        parts[i].Life = 20;
                        parts[Id(r)].Life = 4;
                        parts[Id(r)].Ctype = receiver;
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SPRK);
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.FireAlpha = 60;
        look.FireRed = look.Red / 2;
        look.FireGreen = look.Green / 2;
        look.FireBlue = look.Blue / 2;
        look.Mode |= PixelMode.FireSpark;
    }
}
