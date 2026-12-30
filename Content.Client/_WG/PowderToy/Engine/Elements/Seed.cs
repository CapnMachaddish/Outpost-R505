// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SEED.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderTables;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Seed
{
    public static PowderElement Define() => new()
    {
        Name = "SEED",
        Colour = 0x88E788,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = 0.95f,
        AirDrag = 0.005f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.80f,
        Collision = -0.01f,
        Gravity = 0.05f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 19,
        PhotonReflectWavelengths = 0xE00,
        Weight = 36,
        HeatConduct = 32,
        Properties = Props.Powder | Props.NeutronPass,
        HighTemperature = 673.15f,
        HighTemperatureTransition = Pt.FIRE,
        Update = Update,
        Create = Create,
        Graphics = Graphics,
    };

    // Fields used (see also PLNT.cpp):
    // ctype, tmp-tmp4 have the same meaning as in PLNT,
    // but the first bit of ctype is used to determine whether a seed bred with another seed or not.
    // life is used as a timer.

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var temp = parts[i].Temp;

        // Turn into liquid wax under high temperature and pressure
        if (temp > 320.0f && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 50.0f && sim.Random.Chance(1, 150))
        {
            //@ SEED -> MWAX
            sim.CreatePart(i, x, y, Pt.MWAX);

            parts[i].Ctype = 0;
            parts[i].Life = 0;
            parts[i].Tmp = 0;
            parts[i].Tmp2 = 0;
            parts[i].Tmp3 = 0;
            parts[i].Tmp4 = 0;

            return false;
        }

        // Don't do anything at bad temperatures
        if (temp > 343.15f || temp < 278.15f)
        {
            parts[i].Ctype &= ~(0xFF << PlntLife); // Set water to zero
            parts[i].Life = 0;

            return false;
        }

        int water = (parts[i].Ctype >> PlntLife) & 0xFF;

        // Check if we can grow
        if (water > 3)
        {
            int down = Plnt.DetectDown(sim, x, y); // Down gravity direction

            // Set a default direction if can't decide using gravity
            if (down < 0 || down > 7)
                down = 4;

            int up = (down + 4) % 8;

            // Check if there's SAND/SPNG under the seed particle and empty space above
            var downPart = pmap[(y + Directions[down].Y) * XRes + x + Directions[down].X];
            if ((Typ(downPart) == Pt.SAND || Typ(downPart) == Pt.SPNG) && Typ(pmap[(y + Directions[up].Y) * XRes + x + Directions[up].X]) == 0)
            {
                if (parts[i].Life > 200)
                {
                    // Start growth
                    //@ SEED -> PLNT
                    sim.PartChangeType(i, x, y, Pt.PLNT);

                    parts[i].Ctype &= ~((7 << PlntDir) | (3 << PlntPhase)); // Clear direction and phase
                    parts[i].Ctype |= ((up & 7) << PlntDir) | 1; // Set initial growth direction and growth bit
                    parts[i].Life = 15 * water; // Make the first branch longer

                    return true;
                }
                else
                    parts[i].Life++;
            }
            else
                parts[i].Life = 0; // Reset growth counter if we lost contact with ground
        }

        for (var rx = -1; rx <= 1; rx++)
            for (var ry = -1; ry <= 1; ry++)
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];

                    switch (Typ(r))
                    {
                        case Pt.WATR: // Drink water
                            if (water < 31)
                            {
                                sim.KillPart(Id(r));
                                water++;
                                parts[i].Life = 0;
                            }
                            break;
                        case Pt.DEUT: // Heavy water allows extra growth
                            if (water < 255)
                            {
                                sim.KillPart(Id(r));
                                water++;
                                parts[i].Life = 0;
                            }
                            break;
                        case Pt.CBNW:
                        case Pt.DSTW: // Distilled or carbonated water is allowed only in very limited amount
                            if (water < 3)
                            {
                                sim.KillPart(Id(r));
                                water++;
                                parts[i].Life = 0;
                            }
                            break;
                        case Pt.SLTW: // Salty water is harmful
                            if (water > 0)
                            {
                                sim.KillPart(Id(r));
                                water--;
                                parts[i].Life = 0;
                            }
                            break;
                        case Pt.SPNG: // Allow absorbing some water from SPNG
                            if (water < 15 && parts[Id(r)].Life > 0)
                            {
                                parts[Id(r)].Life--;
                                water++;
                                parts[i].Life = 0;
                            }
                            break;
                        case Pt.SEED: // Breed with another seed
                            if (water > 0 && (parts[i].Ctype & 1) == 0 && (parts[Id(r)].Ctype & 1) == 0 && sim.Random.Chance(1, 10))
                            {
                                var ac = parts[i].Ctype;
                                var bc = parts[Id(r)].Ctype;

                                var old_tmpsi = parts[i];
                                var old_tmpsr = parts[Id(r)];

                                // We set breeding bits, so these seeds will no longer breed with others
                                parts[i].Ctype = 1;
                                parts[Id(r)].Ctype = 1;

                                // Inherit colour
                                for (int ind = 0; ind < 3; ind++)
                                {
                                    var bits = new int[2, 2];

                                    for (int kid = 0; kid < 2; kid++)
                                    {
                                        // Decide which allele is chosen from the first parent
                                        if (sim.Random.Chance(1, 2))
                                            bits[kid, 0] = ((ac & (1 << (2 * ind + PlntColour))) != 0) ? 1 : 0;
                                        else
                                            bits[kid, 0] = ((ac & (1 << (1 + 2 * ind + PlntColour))) != 0) ? 1 : 0;

                                        // ... from the second parent
                                        if (sim.Random.Chance(1, 2))
                                            bits[kid, 1] = ((bc & (1 << (2 * ind + PlntColour))) != 0) ? 1 : 0;
                                        else
                                            bits[kid, 1] = ((bc & (1 << (1 + 2 * ind + PlntColour))) != 0) ? 1 : 0;
                                    }

                                    // Set the corresponding genes
                                    parts[i].Ctype |= bits[0, 0] << (2 * ind + PlntColour);
                                    parts[i].Ctype |= bits[0, 1] << (1 + 2 * ind + PlntColour);

                                    parts[Id(r)].Ctype |= bits[1, 0] << (2 * ind + PlntColour);
                                    parts[Id(r)].Ctype |= bits[1, 1] << (1 + 2 * ind + PlntColour);
                                }

                                // Inherit the branching part of tmp - tmp4
                                for (int ind = 0; ind < 5; ind++)
                                {
                                    // Loop over tmp - tmp4
                                    for (int field = 0; field < 4; field++)
                                    {
                                        AddGenes(ref parts[i], field, Gene(sim.Random.Chance(1, 2) ? old_tmpsi : old_tmpsr, field) & (1 << ind));
                                        AddGenes(ref parts[Id(r)], field, Gene(sim.Random.Chance(1, 2) ? old_tmpsi : old_tmpsr, field) & (1 << ind));
                                    }
                                }

                                // Inherit the phases part of tmp - tmp4
                                for (int ind = 5; ind < PlntTotalTmp; ind += 2)
                                {
                                    // Loop over tmp - tmp4
                                    for (int field = 0; field < 4; field++)
                                    {
                                        AddGenes(ref parts[i], field, Gene(sim.Random.Chance(1, 2) ? old_tmpsi : old_tmpsr, field) & (3 << ind));
                                        AddGenes(ref parts[Id(r)], field, Gene(sim.Random.Chance(1, 2) ? old_tmpsi : old_tmpsr, field) & (3 << ind));
                                    }
                                }
                            }
                            break;
                        default:
                            continue;
                    }
                }

        // Update water counter
        parts[i].Ctype &= ~(0xFF << PlntLife);
        parts[i].Ctype |= (water & 0xFF) << PlntLife;

        return false;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Ctype = 0b111011000000;

        int down = Plnt.DetectDown(sim, x, y); // Down gravity direction

        // Use random down direction if can't decide using gravity
        if (down < 0 || down > 7)
            down = sim.Random.Between(0, 7);

        int up = (down + 4) % 8; // Up gravity direction

        sim.Parts[i].Ctype |= (up & 7) << PlntDir;
        sim.Parts[i].Tmp = 0;
        sim.Parts[i].Tmp2 = 0;
        sim.Parts[i].Tmp3 = 0;
        sim.Parts[i].Tmp4 = 0;

        for (int ind = 0; ind < PlntTotalTmp; ind++)
        {
            if (sim.Random.Chance(1, 2))
                sim.Parts[i].Tmp |= 1 << ind;
            if (sim.Random.Chance(1, 2))
                sim.Parts[i].Tmp2 |= 1 << ind;
            if (sim.Random.Chance(1, 2))
                sim.Parts[i].Tmp3 |= 1 << ind;
            if (sim.Random.Chance(1, 2))
                sim.Parts[i].Tmp4 |= 1 << ind;
        }
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int water = (cpart.Ctype >> PlntLife) & 0xFF;

        if (water > 3) // Ready for growth
        {
            look.Red -= 50;
            look.Green -= 50;
            look.Blue -= 50;
        }
        else if (water > 0) // Had a sip of water
        {
            look.Red -= 25;
            look.Green -= 25;
            look.Blue -= 25;
        }

    }

    /// <summary>Reads one of the four fields a seed keeps its genes in.</summary>
    public static int Gene(in Particle part, int field)
    {
        return field switch
        {
            0 => part.Tmp,
            1 => part.Tmp2,
            2 => part.Tmp3,
            _ => part.Tmp4,
        };
    }

    /// <summary>Overwrites one of the four fields a seed keeps its genes in.</summary>
    public static void SetGene(ref Particle part, int field, int value)
    {
        switch (field)
        {
            case 0:
                part.Tmp = value;
                break;
            case 1:
                part.Tmp2 = value;
                break;
            case 2:
                part.Tmp3 = value;
                break;
            default:
                part.Tmp4 = value;
                break;
        }
    }

    private static void AddGenes(ref Particle part, int field, int bits)
    {
        SetGene(ref part, field, Gene(part, field) | bits);
    }
}
