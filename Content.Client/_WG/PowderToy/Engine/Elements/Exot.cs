// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/EXOT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Exot
{
    public static PowderElement Define() => new()
    {
        Name = "EXOT",
        Colour = 0x247BFE,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.3f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.15f,
        Diffusion = 0.00f,
        HotAir = 0.0003f * Cfds,
        Falldown = 2,
        Hardness = 2,
        Weight = 46,
        HeatConduct = 250,
        Properties = Props.Liquid | Props.NeutronPass,
        CarriesTypeIn = 1U << FieldCtype,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
            Life = 1000,
            Tmp = 244,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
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
                    if (rt == Pt.WARP)
                    {
                        if (parts[Id(r)].Tmp2 > 2000 && sim.Random.Chance(1, 100))
                        {
                            parts[i].Tmp2 += 100;
                        }
                    }
                    else if (rt == Pt.EXOT)
                    {
                        if (parts[Id(r)].Ctype == Pt.PROT)
                            parts[i].Ctype = Pt.PROT;
                        if (parts[Id(r)].Life == 1500 && sim.Random.Chance(1, 1000))
                            parts[i].Life = 1500;
                    }
                    else if (rt == Pt.LAVA)
                    {
                        //turn molten TTAN or molten GOLD to molten VIBR
                        if (parts[Id(r)].Ctype == Pt.TTAN || parts[Id(r)].Ctype == Pt.GOLD)
                        {
                            if (sim.Random.Chance(1, 10))
                            {
                                //@ EXOT + LAVA(TTAN/GOLD) -> LAVA(VIBR)
                                parts[Id(r)].Ctype = Pt.VIBR;
                                sim.KillPart(i);
                                return true;
                            }
                        }
                        //molten VIBR will kill the leftover EXOT though, so the VIBR isn't killed later
                        else if (parts[Id(r)].Ctype == Pt.VIBR)
                        {
                            if (sim.Random.Chance(1, 1000))
                            {
                                sim.KillPart(i);
                                return true;
                            }
                        }
                    }
                    if (parts[i].Tmp > 245 && parts[i].Life > 1337)
                        if (rt != Pt.EXOT && rt != Pt.BREC && rt != Pt.DMND && rt != Pt.CLNE && rt != Pt.PRTI && rt != Pt.PRTO && rt != Pt.PCLN && rt != Pt.VOID && rt != Pt.NBHL && rt != Pt.WARP)
                        {
                            if (sim.CreatePart(i, x, y, rt) != -1)
                            {
                                return true;
                            }
                        }
                }
            }
        }

        parts[i].Tmp--;
        parts[i].Tmp2--;
        //reset tmp every 250 frames, gives EXOT it's slow flashing effect
        if (parts[i].Tmp < 1 || parts[i].Tmp > 250)
            parts[i].Tmp = 250;

        if (parts[i].Tmp2 < 1)
            parts[i].Tmp2 = 1;
        else if (parts[i].Tmp2 > 6000)
        {
            parts[i].Tmp2 = 10000;
            if (parts[i].Life < 1001)
            {
                //@ EXOT -> WARP
                sim.PartChangeType(i, x, y, Pt.WARP);
                return true;
            }
        }
        else if (parts[i].Life < 1001)
            sim.Air.Pressure[y / Cell * XCells + x / Cell] += (parts[i].Tmp2 * Cfds) / 160000;

        if (sim.Air.Pressure[y / Cell * XCells + x / Cell] > 200 && parts[i].Temp > 9000 && parts[i].Tmp2 > 200)
        {
            parts[i].Tmp2 = 6000;
            //@ EXOT -> WARP
            sim.PartChangeType(i, x, y, Pt.WARP);
            return true;
        }
        if (parts[i].Tmp2 > 100)
        {
            for (var trade = 0; trade < 9; trade++)
            {
                var rx = sim.Random.Between(-2, 2);
                var ry = sim.Random.Between(-2, 2);
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.EXOT && parts[i].Tmp2 > parts[Id(r)].Tmp2 && parts[Id(r)].Tmp2 >= 0) //diffusion
                    {
                        var tym = parts[i].Tmp2 - parts[Id(r)].Tmp2;
                        if (tym == 1)
                        {
                            parts[Id(r)].Tmp2++;
                            parts[i].Tmp2--;
                            break;
                        }
                        if (tym > 0)
                        {
                            parts[Id(r)].Tmp2 += tym / 2;
                            parts[i].Tmp2 -= tym / 2;
                            break;
                        }
                    }
                }
            }
        }
        if (parts[i].Ctype == Pt.PROT)
        {
            if (parts[i].Temp < 50.0f)
            {
                //@ EXOT(PROT) -> CFLM
                if (sim.CreatePart(i, x, y, Pt.CFLM) != -1) // I don't see how this could fail but whatever
                {
                    return true;
                }
            }
            else
                parts[i].Temp -= 1.0f;
        }
        else if (parts[i].Temp < 273.15f)
        {
            parts[i].Vx = 0;
            parts[i].Vy = 0;
            sim.Air.Pressure[y / Cell * XCells + x / Cell] -= 0.01f;
            parts[i].Tmp--;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        var q = cpart.Temp;
        var b = cpart.Tmp;
        var c = cpart.Tmp2;
        if (cpart.Life < 1001)
        {
            if (ren.Random.Chance(cpart.Tmp2 - 1, 1000))
            {
                float frequency = 0.04045f;
                look.Red = (int) (Math.Sin(frequency * c + 4) * 127 + 150);
                look.Green = (int) (Math.Sin(frequency * c + 6) * 127 + 150);
                look.Blue = (int) (Math.Sin(frequency * c + 8) * 127 + 150);

                look.FireAlpha = 100;
                look.FireRed = 0;
                look.FireGreen = 0;
                look.FireBlue = 0;

                look.Mode |= PixelMode.Flat;
                look.Mode |= PixelMode.Flare;
            }
            else
            {
                float frequency = 0.00045f;
                look.Red = (int) (Math.Sin(frequency * q + 4) * 127 + (b / 1.7));
                look.Green = (int) (Math.Sin(frequency * q + 6) * 127 + (b / 1.7));
                look.Blue = (int) (Math.Sin(frequency * q + 8) * 127 + (b / 1.7));
                look.Alpha = cpart.Tmp / 6;

                look.FireAlpha = look.Alpha;
                look.FireRed = look.Red;
                look.FireGreen = look.Green;
                look.FireBlue = look.Blue;

                look.Mode |= PixelMode.FireAdd;
                look.Mode |= PixelMode.Blur;
            }
        }
        else
        {
            float frequency = 0.01300f;
            look.Red = (int) (Math.Sin(frequency * q + 6.00) * 127 + ((b / 2.9) + 80));
            look.Green = (int) (Math.Sin(frequency * q + 6.00) * 127 + ((b / 2.9) + 80));
            look.Blue = (int) (Math.Sin(frequency * q + 6.00) * 127 + ((b / 2.9) + 80));
            look.Alpha = cpart.Tmp / 6;
            look.FireAlpha = look.Alpha;
            look.FireRed = look.Red;
            look.FireGreen = look.Green;
            look.FireBlue = look.Blue;
            look.Mode |= PixelMode.FireAdd;
            look.Mode |= PixelMode.Blur;
        }
    }
}
