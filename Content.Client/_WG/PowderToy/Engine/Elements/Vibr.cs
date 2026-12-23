// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/VIBR.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Vibr
{
    public static PowderElement Define() => new()
    {
        Name = "VIBR",
        Colour = 0x005000,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.85f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.LifeDec,
        Update = Vibr.Update,
        Graphics = Vibr.Graphics,
        Default =
        {
            Temp = 273.15f,
        },
    };

    private static readonly int[] OrbitRx = { -1, 0, 1, 1, 1, 0, -1, -1 };
    private static readonly int[] OrbitRy = { -1, -1, -1, 0, 1, 1, 1, 0 };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int rndstore = 0;
        if (parts[i].Life == 0) //if not exploding
        {
            //Heat absorption code
            if (parts[i].Temp > 274.65f)
            {
                parts[i].Tmp++;
                parts[i].Temp -= 3;
            }
            else if (parts[i].Temp < 271.65f)
            {
                parts[i].Tmp--;
                parts[i].Temp += 3;
            }
            //Pressure absorption code
            if (sim.Air.Pressure[y / Cell * XCells + x / Cell] > 2.5)
            {
                parts[i].Tmp += 7;
                sim.Air.Pressure[y / Cell * XCells + x / Cell]--;
            }
            else if (sim.Air.Pressure[y / Cell * XCells + x / Cell] < -2.5)
            {
                parts[i].Tmp -= 2;
                sim.Air.Pressure[y / Cell * XCells + x / Cell]++;
            }
            //initiate explosion counter
            if (parts[i].Tmp > 1000)
                parts[i].Life = 750;
        }
        else //if it is exploding
        {
            //Release sparks before explode
            rndstore = (int) sim.Random.Gen();
            if (parts[i].Life < 300)
            {
                var rx = OrbitRx[rndstore & 7];
                var ry = OrbitRy[rndstore & 7];
                rndstore = rndstore >> 3;
                var r = pmap[(y + ry) * XRes + x + rx];
                if (Typ(r) != 0 && Typ(r) != Pt.BREC && (elements[Typ(r)].Properties & Props.Conducts) != 0 && parts[Id(r)].Life == 0)
                {
                    parts[Id(r)].Life = 4;
                    parts[Id(r)].Ctype = Typ(r);
                    sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SPRK);
                }
            }
            //Release all heat
            if (parts[i].Life < 500)
            {
                var rx = rndstore % 7 - 3;
                var ry = (rndstore >> 3) % 7 - 3;
                var r = pmap[(y + ry) * XRes + x + rx];
                if (Typ(r) != 0 && Typ(r) != Pt.VIBR && Typ(r) != Pt.BVBR && (!sim.IsHeatInsulator(parts[Id(r)])))
                {
                    parts[Id(r)].Temp = Restrict(parts[Id(r)].Temp + parts[i].Tmp * 3, MinTemp, MaxTemp);
                    parts[i].Tmp = 0;
                }
            }
            //Explosion code
            if (parts[i].Life == 1)
            {
                if (parts[i].Tmp2 == 0)
                {
                    //@ VIBR/BVBR -> EXOT + ELEC + PHOT + BREC
                    rndstore = (int) sim.Random.Gen();
                    int index = sim.CreatePart(-3, x + OrbitRx[rndstore & 7], y + OrbitRy[rndstore & 7], Pt.ELEC);
                    if (index != -1)
                        parts[index].Temp = 7000;
                    index = sim.CreatePart(-3, x + OrbitRx[(rndstore >> 3) & 7], y + OrbitRy[(rndstore >> 3) & 7], Pt.PHOT);
                    if (index != -1)
                        parts[index].Temp = 7000;
                    index = sim.CreatePart(-1, x + OrbitRx[(rndstore >> 6) & 7], y + OrbitRy[(rndstore >> 6) & 7], Pt.BREC);
                    if (index != -1)
                        parts[index].Temp = 7000;
                    sim.CreatePart(i, x, y, Pt.EXOT);
                    parts[i].Tmp2 = (rndstore >> 9) % 1000;
                    parts[i].Temp = 9000;
                    sim.Air.Pressure[y / Cell * XCells + x / Cell] += 50;

                    return true;
                }
                else
                {
                    parts[i].Tmp2 = 0;
                    parts[i].Temp = 273.15f;
                    parts[i].Tmp = 0;
                }
            }
        }
        //Neighbor check loop
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (parts[i].Life != 0)
                    {
                        //Makes EXOT around it get tmp to start exploding too
                        if (Typ(r) == Pt.VIBR || Typ(r) == Pt.BVBR)
                        {
                            if (parts[Id(r)].Life == 0)
                                parts[Id(r)].Tmp += 45;
                            else if (parts[i].Tmp2 != 0 && parts[i].Life > 75 && sim.Random.Chance(1, 2))
                            {
                                parts[Id(r)].Tmp2 = 1;
                                parts[i].Tmp = 0;
                            }
                        }
                        else if (Typ(r) == Pt.CFLM)
                        {
                            parts[i].Tmp2 = 1;
                            parts[i].Tmp = 0;
                        }
                    }
                    else
                    {
                        //Melts into EXOT
                        if (Typ(r) == Pt.EXOT && sim.Random.Chance(1, 25))
                        {
                            //@ VIBR/BVBR + EXOT -> 2xEXOT
                            sim.PartChangeType(i, x, y, Pt.EXOT);
                            return true;
                        }
                    }
                    //@ VIBR + ANAR -> BVBR
                    if (parts[i].Type != Pt.BVBR && Typ(r) == Pt.ANAR)
                    {
                        sim.PartChangeType(i, x, y, Pt.BVBR);
                        sim.Air.Pressure[y / Cell * XCells + x / Cell] -= 1;
                    }
                }
            }
        }
        for (var trade = 0; trade < 9; trade++)
        {
            if ((trade % 2) == 0)
                rndstore = (int) sim.Random.Gen();
            var rx = rndstore % 7 - 3;
            rndstore >>= 3;
            var ry = rndstore % 7 - 3;
            rndstore >>= 3;
            if (rx != 0 || ry != 0)
            {
                var r = pmap[(y + ry) * XRes + x + rx];
                if (Typ(r) != Pt.VIBR && Typ(r) != Pt.BVBR)
                    continue;
                if (parts[i].Tmp > parts[Id(r)].Tmp)
                {
                    var transfer = parts[i].Tmp - parts[Id(r)].Tmp;
                    parts[Id(r)].Tmp += transfer / 2;
                    parts[i].Tmp -= transfer / 2;
                    break;
                }
            }
        }
        parts[i].Tmp = Clamp(parts[i].Tmp, 0, 1 << 15);
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int gradient = cpart.Tmp / 10;
        if (gradient >= 100 || cpart.Life != 0)
        {
            look.Red = (int) (Math.Abs(Math.Sin(Math.Exp((750.0f - cpart.Life) / 170))) * 200.0f);
            if (cpart.Tmp2 != 0)
            {
                look.Green = look.Red;
                look.Blue = 255;
            }
            else
            {
                look.Green = 255;
                look.Blue = look.Red;
            }

            look.FireAlpha = 90;
            look.FireRed = look.Red;
            look.FireGreen = look.Green;
            look.FireBlue = look.Blue;
            look.Mode = PixelMode.None;
            look.Mode |= PixelMode.FireBlend;
        }
        else if (gradient < 100)
        {
            look.Red += (int) Restrict(gradient * 2.0f, 0, 255);
            look.Green += (int) Restrict(gradient * 2.0f, 0, 175);
            look.Blue += (int) Restrict(gradient * 2.0f, 0, 255);
            look.FireAlpha = (int) Restrict(gradient * .6f, 0, 60);
            look.FireRed = look.Red / 2;
            look.FireGreen = look.Green / 2;
            look.FireBlue = look.Blue / 2;
            look.Mode |= PixelMode.FireBlend;
        }
    }
}
