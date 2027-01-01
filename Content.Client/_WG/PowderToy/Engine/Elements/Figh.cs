// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FIGH.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Figh
{
    public static PowderElement Define() => new()
    {
        Name = "FIGH",
        Colour = 0xFFE0A0,
        MenuVisible = true,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.5f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.2f,
        Loss = 1.0f,
        Collision = 0.0f,
        Gravity = 0.0f,
        NewtonianGravity = 0.0f,
        Diffusion = 0.0f,
        HotAir = 0.00f * Cfds,
        Hardness = 0,
        Weight = 50,
        HeatConduct = 0,
        Properties = Props.Energy | Props.NoCtypeDraw,
        CarriesTypeIn = 1U << FieldCtype,
        HighTemperature = 620.0f,
        HighTemperatureTransition = Pt.FIRE,
        Update = Update,
        Graphics = Stkm.Graphics,
        CreateAllowed = CreateAllowed,
        ChangeType = ChangeType,
        Default =
        {
            Temp = RoomTemp + 14.6f + 273.15f,
            Life = 100,
        },
    };

    // .tmp = id into fighters[] array

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var elements = sim.Elements;
        if (parts[i].Tmp < 0 || parts[i].Tmp >= MaxFighters)
        {
            sim.KillPart(i);
            return true;
        }
        Stickman figh = sim.Fighters[Slot(parts[i].Tmp)];

        // We will measure distance not between FIGH's and STKM's heads,
        // but between their knees' midpoints, because STKM's ID isn't available.
        Vec2f midLegs = (figh.Legs[0] + figh.Legs[2]) * 0.5f;
        Vec2f target = midLegs;

        float dist = XRes + YRes; // just an upper bound
        var distVec = new Vec2f(0, 0);
        bool anyStkm = false;

        // Determine our target STKM if it exists
        if (sim.Player.Spwn && sim.Player.Elem != Pt.INVIS)
        {
            var midLegsStkm = (sim.Player.Legs[0] + sim.Player.Legs[2]) * 0.5f;

            dist = Hypot(midLegs.X - midLegsStkm.X, midLegs.Y - midLegsStkm.Y);
            distVec = midLegsStkm - midLegs;
            target = midLegsStkm;
            anyStkm = true;
        }

        if (sim.Player2.Spwn && sim.Player2.Elem != Pt.INVIS)
        {
            var midLegsStkm = (sim.Player2.Legs[0] + sim.Player2.Legs[2]) * 0.5f;
            float dist2 = Hypot(midLegs.X - midLegsStkm.X, midLegs.Y - midLegsStkm.Y);

            if (!anyStkm || dist2 < dist)
            {
                dist = dist2;
                distVec = midLegsStkm - midLegs;
                target = midLegsStkm;
                anyStkm = true;
            }
        }

        // Since downVec is normalized, these are projections
        float horizSign = figh.DownVec.X * distVec.Y - figh.DownVec.Y * distVec.X; // > 0 means "left", < 0 means "right"
        float vertSign = figh.DownVec.X * distVec.X + figh.DownVec.Y * distVec.Y; // > 0 means "down", < 0 means "up"

        // Check if we have a "dangerous" element.
        // We don't allow energy particles since these shoot in a "laser beam" fashion
        int elem = figh.Elem;
        bool shootable = (elements[elem].Properties & (Props.Gas | Props.Powder | Props.Liquid)) != 0;
        bool harmful = (elements[elem].Properties & (Props.Deadly | Props.Radioactive)) != 0
            || elements[elem].Default.Temp >= 373.15f
            || elements[elem].Default.Temp <= 173.15;
        bool dangerous = elem == Pt.LIGH || (shootable && harmful);

        float cutoff = 0;
        if (dangerous)
        {
            float loss = elements[elem].Loss;
            float g = elements[elem].Gravity;

            if (loss > 0.99f) loss = 0.95f;
            if (g < 0.01f) g = 1.0f;

            // A completely bogus formula inspired by physics
            cutoff = Min(70.0f, Min(4.0f / (1.0f - loss), Sqrt(400.0f / g)));

            // Set a default cutoff for things other than powders and liquids
            if ((elements[elem].Properties & (Props.Powder | Props.Liquid)) == 0)
                cutoff = 25;

            // Shoot
            float spread = (float) sim.Random.Between(-5, 5);
            if (anyStkm && Abs(horizSign) < (spread + cutoff) && Abs(horizSign) > (spread + cutoff - 5.0f) &&
                    Abs(vertSign) < 10.0f && figh.Pdir == -Sign(horizSign))
                figh.Comm = 8;
        }

        // This is minimal when dist = cutoff
        float score = Abs(dist - cutoff) + cutoff;

        // Do something if we got hurt.
        // The chance() statement will be always true when life <= 20
        if (parts[i].Life < figh.PrevLife && parts[i].Life > 0 && sim.Random.Chance(20, (uint) parts[i].Life))
        {
            if (sim.Random.Chance(1, 2))
            {
                figh.Comm = 0;

                // Change direction randomly
                if (sim.Random.Chance(4, 5))
                    figh.Comm = sim.Random.Between(1, 2); // Left/right
                if (sim.Random.Chance(1, 5))
                    figh.Comm |= 4; // Add jump
                else if (figh.IsSwimming && sim.Random.Chance(1, 5))
                    figh.Comm |= 8; // Add down
            }
            else
            {
                // Flip direction
                if ((figh.Pcomm & 1) != 0)
                    figh.Comm = 2;
                else if ((figh.Pcomm & 2) != 0)
                    figh.Comm = 1;
                else
                    figh.Comm = 4 + sim.Random.Between(1, 2);
            }
        }
        else if (anyStkm) // Seek STKM
        {
            // Try to "hit" a stickman by jumping
            if (!dangerous && elem != Pt.DCEL && dist <= 2.0f)
                figh.Comm |= 4;

            // Compare rounded values to avoid jitter effects
            if (ToInt(score) >= ToInt(figh.PrevScore))
            {
                // Increase a "stuck" counter
                figh.Frustration++;

                if (figh.Frustration > 10)
                {
                    if (sim.Random.Chance(2, 3))
                    {
                        // Move based on relative position
                        figh.Comm = horizSign > 0 ? 1 : 2;
                        if ((dist < 20.0f || figh.IsSwimming) && vertSign < -10.0f)
                            figh.Comm |= 4;
                        if (figh.IsSwimming && vertSign > 10.0f)
                            figh.Comm |= 8;
                    }
                    else if (sim.Random.Chance(2, 3))
                        figh.Comm |= 4; // Try jumping
                    else if (figh.IsSwimming && sim.Random.Chance(2, 3))
                        figh.Comm |= 8; // Try swimming down
                    else
                    {
                        figh.Comm = 0;

                        // Change direction randomly
                        if (sim.Random.Chance(4, 5))
                            figh.Comm = sim.Random.Between(0, 1); // Left/right
                        if (sim.Random.Chance(1, 5))
                            figh.Comm |= 4; // Add jump
                        else if (figh.IsSwimming && sim.Random.Chance(1, 5))
                            figh.Comm |= 8; // Add down
                    }

                    figh.Frustration = 0;
                }
            }
            else
                figh.Frustration = 0;
        }
        else if (sim.Random.Chance(1, 5))
            figh.Comm = 0;

        // Save current score and life for future comparison
        figh.PrevScore = score;
        figh.PrevLife = parts[i].Life;

        figh.Pcomm = figh.Comm;

        Stkm.RunStickman(figh, sim, i, x, y, surroundSpace, nt);
        return false;
    }

    public static bool CreateAllowed(PowderSimulation sim, int i, int x, int y, int t)
    {
        return Figh.CanAlloc(sim);
    }

    public static void ChangeType(PowderSimulation sim, int i, int x, int y, int from, int to)
    {
        if (to == Pt.FIGH)
        {
            sim.Parts[i].Tmp = Figh.Alloc(sim);
            if (sim.Parts[i].Tmp >= 0)
                Figh.NewFighter(sim, sim.Parts[i].Tmp, i, Pt.DUST);
        }
        else
        {
            Free(sim, Slot(sim.Parts[i].Tmp));
        }
    }

    /// <summary>A fighter's place in the list. Pipes and stores can hand one a number that isn't a place at all.</summary>
    public static int Slot(int tmp) => (byte) tmp % MaxFighters;

    public static bool CanAlloc(PowderSimulation sim)
    {
        return sim.FighterCount < MaxFighters;
    }

    public static int Alloc(PowderSimulation sim)
    {
        if (sim.FighterCount >= MaxFighters)
            return -1;
        int i = 0;
        while (i < MaxFighters && sim.Fighters[i].Spwn)
            i++;
        if (i < MaxFighters)
        {
            sim.Fighters[i].Spwn = true;
            sim.Fighters[i].Elem = Pt.DUST;
            sim.FighterCount++;
            return i;
        }
        else return -1;
    }

    public static void Free(PowderSimulation sim, int i)
    {
        if (sim.Fighters[i].Spwn)
        {
            sim.Fighters[i].Spwn = false;
            sim.FighterCount--;
        }
    }

    public static void NewFighter(PowderSimulation sim, int fighterID, int i, int elem)
    {
        Stkm.InitLegs(sim, sim.Fighters[fighterID], i);
        if (elem > 0 && elem < ElementCount)
            sim.Fighters[fighterID].Elem = elem;
        sim.Fighters[fighterID].Spwn = true;

        sim.Fighters[fighterID].Frustration = 0;
        sim.Fighters[fighterID].PrevLife = 100;
        sim.Fighters[fighterID].PrevScore = 0;
    }
}
