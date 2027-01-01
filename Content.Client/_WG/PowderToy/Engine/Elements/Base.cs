// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BASE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Base
{
    public static PowderElement Define() => new()
    {
        Name = "BASE",
        Colour = 0x90D5FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.5f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.97f,
        Loss = 0.96f,
        Collision = 0.0f,
        Gravity = 0.08f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Hardness = 0,
        Weight = 16,
        HeatConduct = 31,
        HeatCapacity = 1.5f,
        Properties = Props.Liquid | Props.Deadly,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Life = 76,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;

        //Reset spark effect
        parts[i].Tmp = 0;

        if (parts[i].Life < 1)
            parts[i].Life = 1;

        if (parts[i].Life > 100)
            parts[i].Life = 100;

        float pres = sim.Air.Pressure[y / Cell * XCells + x / Cell];

        //Base evaporates into BOYL or increases concentration
        if (parts[i].Life < 100 && pres < 10.0f && parts[i].Temp > (120.0f + 273.15f))
        {
            //Slow down boiling
            if (sim.Random.Chance(1, 20))
            {
                //This way we preserve the total amount of concentrated BASE in the solution
                if (sim.Random.Chance(1, (uint) (parts[i].Life + 1)))
                {
                    //@ BASE -> BOYL
                    sim.CreatePartTempVel(i, x, y, Pt.BOYL);
                    return true;
                }
                else
                {
                    parts[i].Life++;
                    //Enthalpy of vaporization
                    parts[i].Temp -= 20.0f / ((float) parts[i].Life);
                }
            }
        }

        //Base's freezing point lowers with its concentration
        if (parts[i].Temp < (273.15f - ((float) parts[i].Life) / 4.0f))
        {
            //@ BASE -> ICE(BASE)
            //We don't save base's concentration, so ICEI(BASE) will unfreeze into life = 0
            sim.CreatePartTempVel(i, x, y, Pt.ICEI);
            parts[i].Ctype = Pt.BASE;
            parts[i].Life = 0;
            return true;
        }

        //Reactions
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    int rt = Typ(r);

                    //Don't react with some elements
                    if (rt != Pt.BASE && rt != Pt.SALT && rt != Pt.SLTW && rt != Pt.BOYL && rt != Pt.MERC &&
                                rt != Pt.BMTL && rt != Pt.BRMT && rt != Pt.SOAP && rt != Pt.CLNE && rt != Pt.PCLN &&
                            !(rt == Pt.ICEI && parts[Id(r)].Ctype == Pt.BASE) && !(rt == Pt.SNOW && parts[Id(r)].Ctype == Pt.BASE) &&
                            !(rt == Pt.SPRK && parts[Id(r)].Ctype == Pt.BMTL) && !(rt == Pt.SPRK && parts[Id(r)].Ctype == Pt.BRMT))
                    {
                        //Base is diluted by water
                        if (parts[i].Life > 1 && (rt == Pt.WATR || rt == Pt.DSTW || rt == Pt.CBNW))
                        {
                                if (sim.Random.Chance(1, 20))
                            {
                                int saturh = parts[i].Life / 2;

                                //@ BASE + WATR/DSTW/CBNW -> 2xBASE
                                sim.CreatePartTempVel(Id(r), x + rx, y + ry, Pt.BASE);
                                parts[Id(r)].Life = saturh;
                                parts[Id(r)].Temp += ((float) saturh) / 10.0f;
                                parts[i].Life -= saturh;
                            }
                        } //Base neutralizes acid
                        else if (rt == Pt.ACID)
                        {
                            if (parts[Id(r)].Life > 50 && parts[i].Life > 0)
                            {
                                parts[Id(r)].Life--;
                                parts[i].Life--;
                            }

                            //@ BASE + ACID -> 2xSLTW
                            if (parts[Id(r)].Life <= 50)
                                sim.CreatePartTempVel(Id(r), x + rx, y + ry, Pt.SLTW);
                            if (parts[i].Life <= 0)
                            {
                                sim.CreatePartTempVel(i, x, y, Pt.SLTW);
                                return true;
                            }
                        } //Base neutralizes CAUS
                        else if (rt == Pt.CAUS)
                        {
                            if (parts[Id(r)].Life > 50 && parts[i].Life > 0)
                            {
                                parts[Id(r)].Life--;
                                parts[i].Life--;
                            }

                            //@ BASE + CAUS -> SLTW
                            if (parts[Id(r)].Life <= 50)
                                sim.KillPart(Id(r));
                            if (parts[i].Life <= 0)
                            {
                                sim.CreatePartTempVel(i, x, y, Pt.SLTW);
                                return true;
                            }
                        } //@ BASE + OIL -> SOAP
                        else if (parts[i].Life >= 70 && rt == Pt.OIL)
                        {
                            sim.CreatePartTempVel(i, x, y, Pt.SOAP);
                            sim.KillPart(Id(r));
                            return true;
                        } //@ BASE + GOO -> BASE + GEL
                        else if (parts[i].Life > 1 && rt == Pt.GOO)
                        {
                            sim.CreatePartTempVel(Id(r), x + rx, y + ry, Pt.GEL);
                            parts[i].Life--;
                        } //@ BASE + BCOL -> BASE + GUNP
                        else if (parts[i].Life > 1 && rt == Pt.BCOL)
                        {
                            sim.CreatePartTempVel(Id(r), x + rx, y + ry, Pt.GUNP);
                            parts[i].Life--;
                        } //@ BASE + LAVA(ROCK) -> MERC
                            else if (rt == Pt.LAVA && parts[Id(r)].Ctype == Pt.ROCK && pres >= 10.0f && sim.Random.Chance(1, 1000))
                        {
                            sim.CreatePartTempVel(i, x, y, Pt.MERC);
                            sim.KillPart(Id(r));
                            return true;
                        } //Base rusts conductive solids
                        else if (parts[i].Life >= 10 &&
                                    (elements[rt].Properties & (Props.Solid | Props.Conducts)) == (Props.Solid | Props.Conducts) && sim.Random.Chance(1, 10))
                        {
                            //@ BASE + conductive solid -> BASE + BMTL
                            sim.CreatePartTempVel(Id(r), x + rx, y + ry, Pt.BMTL);
                            parts[Id(r)].Tmp = sim.Random.Between(20, 29);
                            parts[i].Life--;
                            //Draw a spark effect
                            parts[i].Tmp = 1;
                        } //Base destroys a substance slower if acid destroys it faster
                        else if (elements[rt].Hardness > 0 && elements[rt].Hardness < 50 &&
                                parts[i].Life >= (2 * elements[rt].Hardness) && sim.Random.Chance(50 - elements[rt].Hardness, 1000))
                        {
                            sim.KillPart(Id(r));
                            parts[i].Life -= 2;
                            //Draw a spark
                            parts[i].Tmp = 1;
                        }
                    }
                }
            }
        }

        //Diffusion
        for (var trade = 0; trade < 2; trade++)
        {
            var rx = sim.Random.Between(-1, 1);
            var ry = sim.Random.Between(-1, 1);
            if (rx != 0 || ry != 0)
            {
                var r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0)
                    continue;
                if (Typ(r) == Pt.BASE && parts[i].Life > parts[Id(r)].Life && parts[i].Life > 1)
                {
                    int temp = parts[i].Life - parts[Id(r)].Life;
                    if (temp == 1)
                    {
                        parts[Id(r)].Life++;
                        parts[i].Life--;
                    }
                    else if (temp > 0)
                    {
                        parts[Id(r)].Life += temp / 2;
                        parts[i].Life -= temp / 2;
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int s = cpart.Life;

        if (s <= 25)
        {
            look.Red = 0x33;
            look.Green = 0x4C;
            look.Blue = 0xD8;
        }
        else if (s <= 50)
        {
            look.Red = 0x58;
            look.Green = 0x83;
            look.Blue = 0xE8;
        }
        else if (s <= 75)
        {
            look.Red = 0x7D;
            look.Green = 0xBA;
            look.Blue = 0xF7;
        }

        look.Mode |= PixelMode.Blur;

        if (cpart.Tmp == 1)
            look.Mode |= PixelMode.Spark;

    }
}
