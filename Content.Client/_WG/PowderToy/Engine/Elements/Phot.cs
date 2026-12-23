// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PHOT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Phot
{
    public static PowderElement Define() => new()
    {
        Name = "PHOT",
        Colour = 0xFFFFFF,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 1.00f,
        Loss = 1.00f,
        Collision = -0.99f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = -1,
        HeatConduct = 251,
        Properties = Props.Energy | Props.PhotonPass | Props.LifeDec | Props.LifeKillDec,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Temp = RoomTemp + 900.0f + 273.15f,
            Life = 680,
            Ctype = 0x3FFFFFFF,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;

        if ((parts[i].Ctype & 0x3FFFFFFF) == 0) {
            sim.KillPart(i);
            return true;
        }
        if (parts[i].Temp > 506)
            if (sim.Random.Chance(1, 10))
                Fire.Update(sim, i, x, y, surroundSpace, nt);
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                var r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0)
                    continue;
                if (Typ(r) == Pt.ISOZ || Typ(r) == Pt.ISZS)
                {
                    if (sim.Random.Chance(1, 400))
                    {
                        parts[i].Vx *= 0.90f;
                        parts[i].Vy *= 0.90f;
                        //@ PHOT + ISOZ/ISZS -> 2xPHOT
                        sim.CreatePart(Id(r), x + rx, y + ry, Pt.PHOT);
                        var rrr = sim.Random.Between(0, 359) * MathF.PI / 180.0f;
                        int rr;
                        if (Typ(r) == Pt.ISOZ)
                            rr = (int) (sim.Random.Between(128, 255) / 127.0f);
                        else
                            rr = (int) (sim.Random.Between(128, 355) / 127.0f);
                        parts[Id(r)].Vx = rr * Cos(rrr);
                        parts[Id(r)].Vy = rr * Sin(rrr);
                        sim.Air.Pressure[y / Cell * XCells + x / Cell] -= 15.0f * Cfds;
                    }
                }
                else if ((Typ(r) == Pt.QRTZ || Typ(r) == Pt.PQRT) && ry == 0 && rx == 0)//if on QRTZ
                {
                    float a = sim.Random.Between(0, 359) * MathF.PI / 180.0f;
                    parts[i].Vx = 3.0f * Cos(a);
                    parts[i].Vy = 3.0f * Sin(a);
                    if (parts[i].Ctype == 0x3FFFFFFF)
                        parts[i].Ctype = 0x1F << sim.Random.Between(0, 25);
                    if (parts[i].Life != 0)
                        parts[i].Life++; //Delay death
                }
                else if (Typ(r) == Pt.BGLA && ry == 0 && rx == 0)//if on BGLA
                {
                    float a = sim.Random.Between(-50, 50) * 0.001f;
                    float rx2 = Cos(a), ry2 = Sin(a), vx, vy;
                    vx = rx2 * parts[i].Vx + ry2 * parts[i].Vy;
                    vy = rx2 * parts[i].Vy - ry2 * parts[i].Vx;
                    parts[i].Vx = vx;
                    parts[i].Vy = vy;
                }
                else if (Typ(r) == Pt.RSST && ry == 0 && rx == 0)//if on RSST, make it solid
                {
                    int ct_under, tmp_under;

                    ct_under = parts[Id(r)].Ctype;
                    tmp_under = parts[Id(r)].Tmp;

                    //If there's a correct ctype set, solidify RSST into it
                    if (ct_under > 0 && ct_under < ElementCount)
                    {
                        //@ PHOT + RSST(ctype) -> ctype
                        sim.CreatePart(Id(r), x, y, ct_under);

                        //If there's a correct tmp set, use it for ctype
                        if (tmp_under > 0 && tmp_under < ElementCount && (elements[ct_under].CarriesTypeIn & (1U << FieldCtype)) != 0)
                            parts[Id(r)].Ctype = tmp_under;
                    }
                    else //@ PHOT + RSST -> RSSS
                        sim.PartChangeType(Id(r), x, y, Pt.RSSS); //Default to RSSS if no ctype

                    sim.KillPart(i);

                    return true;
                }
                else if (Typ(r) == Pt.FILT && parts[Id(r)].Tmp == 9)
                {
                    parts[i].Vx += ((float) sim.Random.Between(-500, 500)) / 1000.0f;
                    parts[i].Vy += ((float) sim.Random.Between(-500, 500)) / 1000.0f;
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int x = 0;
        look.Red = look.Green = look.Blue = 0;
        for (x = 0; x < 12; x++) {
            look.Red += (cpart.Ctype >> (x + 18)) & 1;
            look.Blue += (cpart.Ctype >> x) & 1;
        }
        for (x = 0; x < 12; x++)
            look.Green += (cpart.Ctype >> (x + 9)) & 1;
        x = 624 / (look.Red + look.Green + look.Blue + 1);
        look.Red *= x;
        look.Green *= x;
        look.Blue *= x;

        look.FireAlpha = 100;
        look.FireRed = look.Red;
        look.FireGreen = look.Green;
        look.FireBlue = look.Blue;

        look.Mode &= ~PixelMode.Flat;
        look.Mode |= PixelMode.FireAdd | PixelMode.Add | PixelMode.NoDecoration;
        if ((cpart.Flags & FlagPhotdeco) != 0)
        {
            look.Mode &= ~PixelMode.NoDecoration;
        }
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        float a = sim.Random.Between(0, 7) * 0.78540f;
        sim.Parts[i].Vx = 3.0f * Cos(a);
        sim.Parts[i].Vy = 3.0f * Sin(a);
        if (Typ(sim.Map[y * XRes + x]) == Pt.FILT)
            sim.Parts[i].Ctype = Filt.InteractWavelengths(sim, ref sim.Parts[Id(sim.Map[y * XRes + x])], sim.Parts[i].Ctype);
    }
}
