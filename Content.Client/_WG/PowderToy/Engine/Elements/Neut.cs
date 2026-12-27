// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/NEUT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;
using static Content.Client._WG.PowderToy.Engine.PowderTables;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Neut
{
    public static PowderElement Define() => new()
    {
        Name = "NEUT",
        Colour = 0x20E0FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 1.00f,
        Loss = 1.00f,
        Collision = -0.99f,
        Gravity = 0.0f,
        Diffusion = 0.01f,
        HotAir = 0.002f * Cfds,
        Hardness = 0,
        Weight = -1,
        HeatConduct = 60,
        Properties = Props.Energy | Props.Deadly | Props.LifeDec | Props.LifeKillDec,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Temp = RoomTemp + 4.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        uint pressureFactor = (uint) (3 + (int) sim.Air.Pressure[y / Cell * XCells + x / Cell]);
        for (int rx = -1; rx <= 1; rx++)
        {
            for (int ry = -1; ry <= 1; ry++)
            {
                var r = pmap[(y + ry) * XRes + x + rx];
                switch (Typ(r))
                {
                case Pt.WATR:
                    //@ NEUT + WATR -> NEUT + DSTW
                    if (sim.Random.Chance(3, 20))
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.DSTW);
                    goto case Pt.ICEI;
                case Pt.ICEI:
                case Pt.SNOW:
                    parts[i].Vx *= 0.995f;
                    parts[i].Vy *= 0.995f;
                    break;
                case Pt.PLUT:
                    if (sim.Random.Chance((int) pressureFactor, 1000))
                    {
                        if (sim.Random.Chance(1, 3))
                        {
                            //@ NEUT + PLUT -> NEUT + URAN/LAVA(PLUT)
                            sim.CreatePart(Id(r), x + rx, y + ry, sim.Random.Chance(2, 3) ? Pt.LAVA : Pt.URAN);
                            parts[Id(r)].Temp = MaxTemp;
                            if (parts[Id(r)].Type == Pt.LAVA) {
                                parts[Id(r)].Tmp = 100;
                                parts[Id(r)].Ctype = Pt.PLUT;
                            }
                        }
                        else
                        {
                            //@ NEUT + PLUT -> 2xNEUT
                            sim.CreatePart(Id(r), x + rx, y + ry, Pt.NEUT);
                            parts[Id(r)].Vx = 0.25f * parts[Id(r)].Vx + parts[i].Vx;
                            parts[Id(r)].Vy = 0.25f * parts[Id(r)].Vy + parts[i].Vy;
                        }
                        sim.Air.Pressure[y / Cell * XCells + x / Cell] += 10.0f * Cfds; //Used to be 2, some people said nukes weren't powerful enough
                        Fire.Update(sim, i, x, y, surroundSpace, nt);
                    }
                    break;
                case Pt.DEUT:
                    if (sim.Random.Chance((int) (pressureFactor + 1 + (uint) (parts[Id(r)].Life / 100)), 1000))
                    {
                        //@ NEUT + DEUT -> 2xNEUT
                        DeutExplosion(sim, parts[Id(r)].Life, x + rx, y + ry, Restrict(parts[Id(r)].Temp + parts[Id(r)].Life * 500.0f, MinTemp, MaxTemp), Pt.NEUT);
                        sim.KillPart(Id(r));
                    }
                    break;
                case Pt.GUNP:
                    //@ NEUT + GUNP -> NEUT + DUST
                    if (sim.Random.Chance(3, 200))
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.DUST);
                    break;
                case Pt.DYST:
                    //@ NEUT + DYST -> NEUT + YEST
                    if (sim.Random.Chance(3, 200))
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.YEST);
                    break;
                case Pt.YEST:
                    //@ NEUT + YEST -> NEUT + DYST
                    sim.PartChangeType(Id(r), x + rx, y + ry, Pt.DYST);
                    break;
                case Pt.PLEX:
                    //@ NEUT + PLEX -> NEUT + GOO
                    if (sim.Random.Chance(3, 200))
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.GOO);
                    break;
                case Pt.NITR:
                    //@ NEUT + NITR -> NEUT + DESL
                    if (sim.Random.Chance(3, 200))
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.DESL);
                    break;
                case Pt.PLNT:
                    //@ NEUT + PLNT -> NEUT + WOOD
                    if (sim.Random.Chance(1, 20))
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.WOOD);
                    break;
                case Pt.DESL:
                case Pt.OIL:
                    //@ NEUT + DESL/OIL -> NEUT + GAS
                    if (sim.Random.Chance(3, 200))
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.GAS);
                    break;
                case Pt.COAL:
                    //@ NEUT + COAL -> NEUT + WOOD
                    if (sim.Random.Chance(1, 20))
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.WOOD);
                    break;
                case Pt.BCOL:
                    //@ NEUT + BCOL -> NEUT + SAWD
                    if (sim.Random.Chance(1, 20))
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.SAWD);
                    break;
                case Pt.DUST:
                    //@ NEUT + DUST -> NEUT + FWRK
                    if (sim.Random.Chance(1, 20))
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.FWRK);
                    break;
                case Pt.FWRK:
                    if (sim.Random.Chance(1, 20))
                        parts[Id(r)].Ctype = Pt.DUST;
                    break;
                case Pt.ACID:
                    //@ NEUT + ACID -> NEUT + ISOZ
                    if (sim.Random.Chance(1, 20))
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.ISOZ);
                    break;
                case Pt.TTAN:
                    if (sim.Random.Chance(1, 20))
                    {
                        sim.KillPart(i);
                        return true;
                    }
                    break;
                case Pt.EXOT:
                    if (sim.Random.Chance(1, 20))
                        parts[Id(r)].Life = 1500;
                    break;
                case Pt.RFRG:
                    //@ NEUT + RFRG -> NEUT + GAS/CAUS
                    if (sim.Random.Chance(1, 2))
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.GAS);
                    else
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.CAUS);
                    break;
                case Pt.RSSS:
                    if (rx == 0 && ry == 0)
                    {
                        int ct_under, tmp_under;

                        ct_under = parts[Id(r)].Ctype;
                        tmp_under = parts[Id(r)].Tmp;

                        //If there's a correct ctype set, liquefy into it
                        if (ct_under > 0 && ct_under < ElementCount)
                        {
                            //@ NEUT + RSSS(ctype) -> ctype
                            sim.CreatePart(Id(r), x, y, ct_under);

                            //If there's a correct tmp set, use it for ctype
                            if (tmp_under > 0 && tmp_under < ElementCount && (elements[ct_under].CarriesTypeIn & (1U << FieldCtype)) != 0)
                                parts[Id(r)].Ctype = tmp_under;
                        }
                        else //@ NEUT + RSSS -> RSST
                            sim.PartChangeType(Id(r), x, y, Pt.RSST); //Default to RSST if no ctype

                        sim.KillPart(i);

                        return true;
                    }
                    break;
                case Pt.BASE:
                    //@ NEUT + BASE -> NEUT + LRBD
                    if (parts[Id(r)].Temp > (50 + 273.15) && sim.Random.Chance(1, 35))
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.LRBD);
                    break;
                case Pt.SEED:
                    if (rx == 0 && ry == 0)
                    {
                        // Flip a random gene with 1/2 chance
                        switch (sim.Random.Between(0, 9))
                        {
                            case 0:
                                parts[Id(r)].Ctype ^= 1 << sim.Random.Between(PlntColour, PlntLife - 1);
                                break;
                            case 1:
                                parts[Id(r)].Tmp ^= 1 << sim.Random.Between(0, PlntTotalTmp - 1);
                                break;
                            case 2:
                                parts[Id(r)].Tmp2 ^= 1 << sim.Random.Between(0, PlntTotalTmp - 1);
                                break;
                            case 3:
                                parts[Id(r)].Tmp3 ^= 1 << sim.Random.Between(0, PlntTotalTmp - 1);
                                break;
                            case 4:
                                parts[Id(r)].Tmp4 ^= 1 << sim.Random.Between(0, PlntTotalTmp - 1);
                                break;
                            default:
                                break;
                        }
                    }
                    break;
                default:
                    break;
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.FireAlpha = 120;
        look.FireRed = 10;
        look.FireGreen = 80;
        look.FireBlue = 120;

        look.Mode |= PixelMode.FireAdd;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        float r = sim.Random.Between(128, 255) / 127.0f;
        float a = sim.Random.Between(0, 359) * MathF.PI / 180.0f;
        sim.Parts[i].Life = sim.Random.Between(480, 959);
        sim.Parts[i].Vx = r * Cos(a);
        sim.Parts[i].Vy = r * Sin(a);
    }

    public static int DeutExplosion(PowderSimulation sim, int n, int x, int y, float temp, int t)//testing a new deut create part
    {
        int i;
        n = n / 50;
        if (n < 1)
            n = 1;
        else if (n > 340)
            n = 340;

        for (int c = 0; c < n; c++)
        {
            i = sim.CreatePart(-3, x, y, t);
            if (i >= 0)
                sim.Parts[i].Temp = temp;
            else if (sim.Full)
                break;
        }
        sim.Air.Pressure[y / Cell * XCells + x / Cell] += (6.0f * Cfds) * n;
        return 0;
    }
}
