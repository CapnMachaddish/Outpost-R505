// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PROT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Prot
{
    public static PowderElement Define() => new()
    {
        Name = "PROT",
        Colour = 0x990000,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 1.00f,
        Loss = 1.00f,
        Collision = -.99f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = -1,
        HeatConduct = 61,
        Properties = Props.Energy | Props.Deadly,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Life = 75,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        sim.Air.Pressure[y / Cell * XCells + x / Cell] -= .003f;
        int under = pmap[y * XRes + x];
        int utype = Typ(under);
        int uID = Id(under);
        switch (utype)
        {
        case Pt.SPRK:
        {
            //remove active sparks
            int sparked = parts[uID].Ctype;
            if (!sim.PartChangeType(uID, x, y, sparked))
            {
                parts[uID].Life = 44 + parts[uID].Life;
                parts[uID].Ctype = 0;
            }
            else
                utype = 0;
            break;
        }
        case Pt.DEUT:
            if (sim.Random.Chance(-((int) sim.Air.Pressure[y / Cell * XCells + x / Cell] - 4) + (parts[uID].Life / 100), 200))
            {
                DeutImplosion(sim, parts[uID].Life, x, y, Restrict(parts[uID].Temp + parts[uID].Life * 500, MinTemp, MaxTemp), Pt.PROT);
                sim.KillPart(uID);
            }
            break;
        case Pt.LCRY:
            //Powered LCRY reaction: PROT->PHOT
            if (parts[uID].Life > 5 && sim.Random.Chance(1, 10))
            {
                //@ PROT + LCRY -> PHOT + LCRY
                sim.PartChangeType(i, x, y, Pt.PHOT);
                parts[i].Life *= 2;
                parts[i].Ctype = 0x3FFFFFFF;
            }
            break;
        case Pt.EXOT:
            parts[uID].Ctype = Pt.PROT;
            break;
        case Pt.WIFI:
            float change;
            if (parts[i].Temp < 173.15f) change = -1000.0f;
            else if (parts[i].Temp < 273.15f) change = -100.0f;
            else if (parts[i].Temp > 473.15f) change = 1000.0f;
            else if (parts[i].Temp > 373.15f) change = 100.0f;
            else change = 0.0f;
            parts[uID].Temp = Restrict(parts[uID].Temp + change, MinTemp, MaxTemp);
            break;
        case Pt.RSSS: //Destroy RSSS
            sim.KillPart(uID);
            sim.KillPart(i);
            return true;
        case Pt.SEED: // Mutate seeds
            if (sim.Random.Chance(1, 2))
            {
                var j = sim.Random.Between(0, 3);
                var k = sim.Random.Between(0, 3);
                int old_tmpj = Seed.Gene(parts[uID], j);
                int old_tmpk = Seed.Gene(parts[uID], k);

                // Swap genes for j-th and k-th phases
                Seed.SetGene(ref parts[uID], j, old_tmpk);
                Seed.SetGene(ref parts[uID], k, old_tmpj);
            }
            break;
        case Pt.NONE:
            //slowly kill if it's not inside an element
            if (parts[i].Life != 0)
            {
                if ((--parts[i].Life) == 0)
                {
                    sim.KillPart(i);
                    return true;
                }
            }
            break;
        default:
            //set off explosives (only when hot because it wasn't as fun when it made an entire save explode)
            if (parts[i].Temp > 273.15f + 500.0f && (elements[utype].Flammable != 0 || elements[utype].Explosive != 0 || utype == Pt.BANG))
            {
                sim.CreatePart(uID, x, y, Pt.FIRE);
                parts[uID].Temp += Restrict((float) (elements[utype].Flammable * 5), MinTemp, MaxTemp);
                sim.Air.Pressure[y / Cell * XCells + x / Cell] += 1.00f;
            }
            //prevent inactive sparkable elements from being sparked
            else if ((elements[utype].Properties & Props.Conducts) != 0 && parts[uID].Life <= 4)
            {
                parts[uID].Life = 40 + parts[uID].Life;
            }
            break;
        }
        //make temp of other things closer to it's own temperature. This will change temp of things that don't conduct, and won't change the PROT's temperature
        if (utype != 0 && utype != Pt.WIFI)
            parts[uID].Temp = Restrict(parts[uID].Temp - (parts[uID].Temp - parts[i].Temp) / 4.0f, MinTemp, MaxTemp);

        //if this proton has collided with another last frame, change it into a heavier element
        if (parts[i].Tmp != 0)
        {
            int newID, element;
            if (parts[i].Tmp > 500000)
            {
                if (utype == Pt.TUNG)
                    element = Pt.AMTR; //@ PROT + TUNG -> AMTR
                else //@ PROT -> SING
                    element = Pt.SING; //particle accelerators are known to create earth-destroying black holes
            }
            else if (parts[i].Tmp > 700)
                element = Pt.PLUT; //@ PROT -> PLUT
            else if (parts[i].Tmp > 420)
                element = Pt.URAN; //@ PROT -> URAN
            else if (parts[i].Tmp > 310)
                element = Pt.POLO; //@ PROT -> POLO
            else if (parts[i].Tmp > 250)
                element = Pt.PLSM; //@ PROT -> PLSM
            else if (parts[i].Tmp > 100)
                element = Pt.O2; //@ PROT -> O2
            else if (parts[i].Tmp > 50)
                element = Pt.CO2; //@ PROT -> CO2
            else
                element = Pt.NBLE; //@ PROT -> NBLE
            newID = sim.CreatePart(-1, x + sim.Random.Between(-1, 1), y + sim.Random.Between(-1, 1), element);
            if (newID >= 0)
                parts[newID].Temp = Restrict(100.0f * parts[i].Tmp, MinTemp, MaxTemp);
            sim.KillPart(i);
            return true;
        }
        //collide with other protons to make heavier materials
        int ahead = sim.Photons[y * XRes + x];
        if (Id(ahead) != i && Typ(ahead) == Pt.PROT)
        {
            float velocity1 = Pow(parts[i].Vx, 2.0f) + Pow(parts[i].Vy, 2.0f);
            float velocity2 = Pow(parts[Id(ahead)].Vx, 2.0f) + Pow(parts[Id(ahead)].Vy, 2.0f);
            float direction1 = Atan2(-parts[i].Vy, parts[i].Vx);
            float direction2 = Atan2(-parts[Id(ahead)].Vy, parts[Id(ahead)].Vx);
            float difference = direction1 - direction2; if (difference < 0) difference += 6.28319f;

            if (difference > 3.12659f && difference < 3.15659f && velocity1 + velocity2 > 10.0f)
            {
                parts[Id(ahead)].Tmp += (int) (velocity1 + velocity2);
                sim.KillPart(i);
                return true;
            }
        }
        return false;
    }

    public static int DeutImplosion(PowderSimulation sim, int n, int x, int y, float temp, int t)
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
        sim.Air.Pressure[y / Cell * XCells + x / Cell] -= (6.0f * Cfds) * n;
        return 0;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.FireAlpha = 7;
        look.FireRed = 250;
        look.FireGreen = 170;
        look.FireBlue = 170;

        look.Mode |= PixelMode.FireBlend;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        float a = sim.Random.Between(0, 35) * 0.17453f;
        sim.Parts[i].Life = 680;
        sim.Parts[i].Vx = 2.0f * Cos(a);
        sim.Parts[i].Vy = 2.0f * Sin(a);
    }
}
