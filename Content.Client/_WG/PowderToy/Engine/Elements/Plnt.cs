// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PLNT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;
using static Content.Client._WG.PowderToy.Engine.PowderTables;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Plnt
{
    public static PowderElement Define() => new()
    {
        Name = "PLNT",
        Colour = 0x0CAC00,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Flammable = 20,
        Hardness = 10,
        PhotonReflectWavelengths = 0x0007C000,
        Weight = 100,
        HeatConduct = 65,
        Properties = Props.Solid | Props.NeutronPenetrate | Props.LifeDec,
        HighTemperature = 573.0f,
        HighTemperatureTransition = Pt.FIRE,
        Update = Update,
        Graphics = Graphics,
    };

    // Fields used for tree growth (see also PLNT.h):
    // ctype: tree or usual PLNT (1 bit), phase (2 bits), direction (3 bits), colour (6 bits), water (8 bits)
    // life: used as a counter in growth
    // tmp-tmp4: branching bitmask (5 bits), new phases (5x2 bits)

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        // Select tree growth code or usual PLNT code
        if ((parts[i].Ctype & 1) != 0)
        {
            var temp = parts[i].Temp;

            // Hot and cold temperature kills tree growth
            if (temp > 373.15f || temp < 223.15f)
            {
                parts[i].Ctype = 0;
                parts[i].Tmp = 0;
                parts[i].Tmp2 = 0;
                parts[i].Tmp3 = 0;
                parts[i].Tmp4 = 0;

                return false;
            }

            // No growth happens at bad temperatures
            if (temp > 343.15f || temp < 278.15f)
                return false;

            // Slow things down
            if (sim.Random.Chance(9, 10))
                return false;

            // Current phase, direction and life
            int phase = (parts[i].Ctype >> PlntPhase) & 0x3;
            int dir = (parts[i].Ctype >> PlntDir) & 0x7;
            int life = (parts[i].Ctype >> PlntLife) & 0xFF;

            int prog = 0;

            // Select a program for the current phase
            switch (phase)
            {
                case 0: prog = parts[i].Tmp; break;
                case 1: prog = parts[i].Tmp2; break;
                case 2: prog = parts[i].Tmp3; break;
                case 3: prog = parts[i].Tmp4; break;
            }

            int si = -1; // Used for create_part calls
            bool stopped = false; // Did the cell stop growing?

            int down = Plnt.DetectDown(sim, x, y); // Down gravity direction (8 means no direction)

            // Do we continue growing?
            if (life > 0)
            {
                // Do we grow forward or branch?
                if (parts[i].Life == 0)
                {
                    // Branching
                    int bmask = prog & 0x1F;
                    int phases = prog >> 5;

                    // Can we branch or it's a dead end?
                    if (bmask != 0)
                    {
                        // Loop through all possible branching directions
                        for (int phi = 0; phi < 5; phi++)
                        {
                            if (((bmask >> phi) & 0x1) != 0)
                            {
                                int ndir = (dir + phi + 6) % 8; // phi = 0 is -90 deg, phi = 1 is -45 deg etc
                                int nphase = phases & 0x3;
                                int nlife = (2 * life) / 3;

                                // Discourage branches which go down
                                if (down < 8)
                                {
                                    // Down
                                    if (ndir == down)
                                        nlife = life / 3;

                                    // Down-left and down-right
                                    if (ndir == ((down + 1) % 8) || ndir == ((down + 7) % 8))
                                        nlife = life / 3;

                                    // Sideways
                                    if (life > 4 && (ndir == ((down + 2) % 8) || ndir == ((down + 6) % 8)))
                                        nlife = life / 2;
                                }

                                si = sim.CreatePart(-1, x + Directions[ndir].X, y + Directions[ndir].Y, Pt.PLNT);
                                if (si >= 0)
                                {
                                    parts[si].Ctype = ((nlife & 0xFF) << PlntLife) | (parts[i].Ctype & (0x3f << PlntColour))
                                            | ((ndir & 7) << PlntDir) | ((nphase & 3) << PlntPhase) | 0x1;

                                    // Reduce the length of diagonal branches by 1/sqrt(2) ~= 0.7
                                    parts[si].Life = (ndir % 2 == 1) ? 7 * nlife : 10 * nlife;

                                    parts[si].Tmp = parts[i].Tmp;
                                    parts[si].Tmp2 = parts[i].Tmp2;
                                    parts[si].Tmp3 = parts[i].Tmp3;
                                    parts[si].Tmp4 = parts[i].Tmp4;
                                }
                            }

                            phases = phases >> 2;
                        }
                    }
                    else
                        stopped = true;
                }
                else
                {
                    // Grow forward
                    si = sim.CreatePart(-1, x + Directions[dir].X, y + Directions[dir].Y, Pt.PLNT);
                    if (si >= 0)
                    {
                        parts[si].Ctype = ((life & 0xFF) << PlntLife) | (parts[i].Ctype & (0x3f << PlntColour))
                                | ((dir & 7) << PlntDir) | ((phase & 3) << PlntPhase) | 0x1;

                        parts[si].Life = parts[i].Life;
                        parts[si].Tmp = parts[i].Tmp;
                        parts[si].Tmp2 = parts[i].Tmp2;
                        parts[si].Tmp3 = parts[i].Tmp3;
                        parts[si].Tmp4 = parts[i].Tmp4;
                    }
                }

                if (!stopped)
                {
                    // Create a stem
                    if (phase != 0 || life < 12)
                    {
                        //@ PLNT -> WOOD
                        sim.CreatePart(i, x, y, Pt.WOOD);

                        parts[i].Ctype = 0;
                        parts[i].Life = 0;
                        parts[i].Tmp = 0;
                        parts[i].Tmp2 = 0;
                        parts[i].Tmp3 = 0;
                        parts[i].Tmp4 = 0;
                    }
                    else
                    {
                        // Thick stem
                        //@ PLNT -> GOO
                        sim.CreatePart(i, x, y, Pt.GOO);

                        parts[i].Ctype = 0;
                        parts[i].Life = 0;
                        parts[i].Tmp = 0;
                        parts[i].Tmp2 = 0;
                        parts[i].Tmp3 = 0;
                        parts[i].Tmp4 = 0;

                        int left_dir = (dir + 6) % 8;
                        int right_dir = (dir + 2) % 8;

                        // Correction for diagonal directions
                        if ((dir % 2) != 0)
                        {
                            left_dir = (dir + 5) % 8;
                            right_dir = (dir + 3) % 8;
                        }

                        sim.CreatePart(-1, x + Directions[left_dir].X, y + Directions[left_dir].Y, Pt.WOOD);
                        sim.CreatePart(-1, x + Directions[right_dir].X, y + Directions[right_dir].Y, Pt.WOOD);
                    }
                }
            }
            else
                stopped = true;

            // Stop growing
            if (stopped)
            {
                // Shoot out a seed
                if (sim.Random.Chance(1, 10))
                {
                    //@ PLNT -> PLNT + SEED
                    si = sim.CreatePart(-1, x + 2 * Directions[dir].X, y + 2 * Directions[dir].Y, Pt.SEED);
                    if (si >= 0)
                    {
                        parts[si].Vx = (float) Directions[dir].X;
                        parts[si].Vy = (float) Directions[dir].Y;

                        // Inherit genome
                        parts[si].Ctype = parts[i].Ctype & (0x3f << PlntColour); // Preserve only the colour
                        parts[si].Tmp = parts[i].Tmp;
                        parts[si].Tmp2 = parts[i].Tmp2;
                        parts[si].Tmp3 = parts[i].Tmp3;
                        parts[si].Tmp4 = parts[i].Tmp4;
                    }
                }

                // Turn into usual plant (but preserve color)
                // We set direction to 7 to tell Graphics() that PLNT needs coloring
                parts[i].Ctype = (parts[i].Ctype & (0x3f << PlntColour)) | (7 << PlntDir);
                parts[i].Life = 0;
                parts[i].Tmp = 0;
                parts[i].Tmp2 = 0;
                parts[i].Tmp3 = 0;
                parts[i].Tmp4 = 0;
            }

            return true;
        }
        else
        { // Usual PLNT code
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        switch (Typ(r))
                        {
                            case Pt.WATR:
                                if (sim.Random.Chance(1, 50))
                                {
                                    //@ PLNT + WATR -> 2xPLNT
                                    var np = sim.CreatePart(Id(r), x + rx, y + ry, Pt.PLNT);
                                    if (np < 0) continue;
                                    parts[np].Life = 0;
                                    parts[np].Ctype = parts[i].Ctype;//Keep the color identical
                                }
                                break;
                            case Pt.LAVA:
                                if (sim.Random.Chance(1, 50))
                                {
                                    //@ PLNT + LAVA -> FIRE + LAVA
                                    sim.PartChangeType(i, x, y, Pt.FIRE);
                                    parts[i].Life = 4;
                                }
                                break;
                            case Pt.SMKE:
                            case Pt.CO2:
                                if (sim.Random.Chance(1, 50))
                                {
                                    sim.KillPart(Id(r));
                                    parts[i].Life = sim.Random.Between(60, 119);
                                }
                                break;
                            case Pt.WOOD:
                                {
                                    var rndstore = sim.Random.Gen();
                                    if (surroundSpace != 0 && (rndstore % 4) == 0 && parts[i].Tmp == 1)
                                    {
                                        rndstore >>= 3;
                                        int nnx = (int) ((rndstore % 3) - 1);
                                        rndstore >>= 2;
                                        int nny = (int) ((rndstore % 3) - 1);
                                        if (nnx != 0 || nny != 0)
                                        {
                                            if (pmap[(y + ry + nny) * XRes + x + rx + nnx] != 0)
                                                continue;
                                            var np = sim.CreatePart(-1, x + rx + nnx, y + ry + nny, Pt.VINE);
                                            if (np < 0) continue;
                                            parts[np].Temp = parts[i].Temp;
                                        }
                                    }
                                }
                                break;
                            default:
                                continue;
                        }
                    }
                }
            }
            if (parts[i].Life == 2)
            {
                for (var rx = -1; rx <= 1; rx++)
                {
                    for (var ry = -1; ry <= 1; ry++)
                    {
                        if (rx != 0 || ry != 0)
                        {
                            var r = pmap[(y + ry) * XRes + x + rx];
                            //@ PLNT + SMKE/CO2 -> PLNT + O2
                            if (r == 0)
                                sim.CreatePart(-1, x + rx, y + ry, Pt.O2);
                        }
                    }
                }
                parts[i].Life = 0;
            }
            if (parts[i].Temp > 350 && parts[i].Temp > parts[i].Tmp2)
                parts[i].Tmp2 = (int) parts[i].Temp;
        }
        return false;
    }

    private static readonly Rgb[] LeafColours =
    {
        0xF3F6F4, // White
        0xFFDF32, // Yellow
        0xFFB7C5, // Pink
        0xFA0019, // Red
        0x80CEC4, // Cyan / light blue
        0x7FFF00, // Bright green
        0x004AB2, // Blue
        0x0CAC00, // Usual PLNT green
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Ctype == 0)
        {
            float maxtemp = Max((float) cpart.Tmp2, cpart.Temp);
            if (maxtemp > 300)
            {
                look.Red += (int) Restrict((maxtemp - 300) / 5, 0, 58);
                look.Green -= (int) Restrict((maxtemp - 300) / 2, 0, 102);
                look.Blue += (int) Restrict((maxtemp - 300) / 5, 0, 70);
            }
            if (maxtemp < 273)
            {
                look.Green += (int) Restrict((273 - maxtemp) / 4, 0, 255);
                look.Blue += (int) Restrict((float) ((273 - maxtemp) / 1.5), 0, 255);
            }
        }
        else
        {
            // Set tree-grown PLNT color
            int colour = (cpart.Ctype >> PlntColour) & 0x3f;

            int cyan = ((colour & 0b110000) != 0) ? 1 : 0;
            int magenta = ((colour & 0b001100) != 0) ? 1 : 0;
            int yellow = ((colour & 0b000011) != 0) ? 1 : 0;

            int ind = 4 * cyan + 2 * magenta + yellow;

            if (0 <= ind && ind < 8)
            {
                look.Red = LeafColours[ind].Red;
                look.Green = LeafColours[ind].Green;
                look.Blue = LeafColours[ind].Blue;
            }
        }

    }

    // Inverse of dir3x3 table
    private static readonly int[, ] InverseDirections = { { 1, 2, 3 }, { 0, 8, 4 }, { 7, 6, 5 } };

    public static int DetectDown(PowderSimulation sim, int x, int y)
    {
        float pGravX = 0;
        float pGravY = 0;

        sim.GetGravityField(x, y, 1.0f, 1.0f, out pGravX, out pGravY);

        float gravLen = (float) HypotDouble(pGravX, pGravY);

        // Normalize gravity
        if (gravLen > 0)
        {
            pGravX /= gravLen;
            pGravY /= gravLen;
        }

        int gravx = 1;
        int gravy = 1;

        if (pGravX > 0.5f)
            gravx = 2;
        if (pGravX < -0.5f)
            gravx = 0;
        if (pGravY > 0.5f)
            gravy = 2;
        if (pGravY < -0.5f)
            gravy = 0;

        return InverseDirections[gravx, gravy];
    }
}
