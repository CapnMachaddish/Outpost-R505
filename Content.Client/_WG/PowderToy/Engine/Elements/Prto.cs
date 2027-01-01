// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PRTO.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderTables;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Prto
{
    public static PowderElement Define() => new()
    {
        Name = "PRTO",
        Colour = 0x0020EB,
        MenuVisible = true,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.005f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid,
        Update = Update,
        Graphics = Graphics,
    };

    /*these are the count values of where the particle gets stored, depending on where it came from
        0 1 2
        7 . 3
        6 5 4
        PRTO does (count+4)%8, so that it will come out at the opposite place to where it came in
        PRTO does +/-1 to the count, so it doesn't jam as easily
    */

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int fe = 0;
        parts[i].Tmp = (int) ((parts[i].Temp - 73.15f) / 100 + 1);
        if (parts[i].Tmp >= Channels) parts[i].Tmp = Channels - 1;
        else if (parts[i].Tmp < 0) parts[i].Tmp = 0;
        for (var count = 0; count < 8; count++)
        {
            var rx = PortalX[count];
            var ry = PortalY[count];
            if (rx != 0 || ry != 0)
            {
                var r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0)
                {
                    fe = 1;
                    for (var nnx = 0 ; nnx < 80; nnx++)
                    {
                        int randomness = (count + sim.Random.Between(-1, 1) + 4) % 8;//add -1,0,or 1 to count
                        ref var currPart = ref sim.Portals[parts[i].Tmp, randomness, nnx];

                        if (currPart.Type == Pt.SPRK)// TODO: make it look better, spark creation
                        {
                            sim.CreatePart(-1, x + 1, y, Pt.SPRK);
                            sim.CreatePart(-1, x + 1, y + 1, Pt.SPRK);
                            sim.CreatePart(-1, x + 1, y - 1, Pt.SPRK);
                            sim.CreatePart(-1, x, y - 1, Pt.SPRK);
                            sim.CreatePart(-1, x, y + 1, Pt.SPRK);
                            sim.CreatePart(-1, x - 1, y + 1, Pt.SPRK);
                            sim.CreatePart(-1, x - 1, y, Pt.SPRK);
                            sim.CreatePart(-1, x - 1, y - 1, Pt.SPRK);
                            currPart = default;
                            break;
                        }
                        else if (currPart.Type != 0)
                        {
                            // We have to save these stickman powers before create_part clears them
                            bool fanPwr = false;
                            bool bootsPwr = false;
                            int fighTmp = -1;

                            if (currPart.Type == Pt.STKM)
                            {
                                sim.Player.Spwn = false;
                                fanPwr = sim.Player.Fan;
                                bootsPwr = sim.Player.RocketBoots;
                            }
                            else if (currPart.Type == Pt.STKM2)
                            {
                                sim.Player2.Spwn = false;
                                fanPwr = sim.Player2.Fan;
                                bootsPwr = sim.Player2.RocketBoots;
                            }
                            else if (currPart.Type == Pt.FIGH)
                            {
                                // Free the reserved entry in fighters[] array, so portal can spawn a new FIGH
                                sim.FighterCount--;
                                sim.Fighters[Figh.Slot(currPart.Tmp)].Spwn = false;
                                fanPwr = sim.Fighters[Figh.Slot(currPart.Tmp)].Fan;
                                bootsPwr = sim.Fighters[Figh.Slot(currPart.Tmp)].RocketBoots;
                            }
                            var np = sim.CreatePart(-1, x + rx, y + ry, currPart.Type);
                            if (np < 0)
                            {
                                if (currPart.Type == Pt.STKM)
                                    sim.Player.Spwn = true;
                                if (currPart.Type == Pt.STKM2)
                                    sim.Player2.Spwn = true;
                                if (currPart.Type == Pt.FIGH)
                                {
                                    sim.FighterCount++;
                                    sim.Fighters[Figh.Slot(currPart.Tmp)].Spwn = true;
                                }
                                continue;
                            }
                            if (parts[np].Type == Pt.STKM)
                            {
                                sim.Player.Fan = fanPwr;
                                sim.Player.RocketBoots = bootsPwr;
                            }
                            else if (parts[np].Type == Pt.STKM2)
                            {
                                sim.Player2.Fan = fanPwr;
                                sim.Player2.RocketBoots = bootsPwr;
                            }
                            else if (parts[np].Type == Pt.FIGH)
                            {
                                // Save correct FIGH .tmp to restore it later
                                fighTmp = parts[np].Tmp;
                                if (0 <= fighTmp && fighTmp < MaxFighters)
                                {
                                    sim.Fighters[Figh.Slot(fighTmp)].Fan = fanPwr;
                                    sim.Fighters[Figh.Slot(fighTmp)].RocketBoots = bootsPwr;
                                }
                            }
                            if (currPart.Vx == 0.0f && currPart.Vy == 0.0f)
                            {
                                // particles that have passed from PIPE into PRTI have lost their velocity, so use the velocity of the newly created particle if the particle in the portal has no velocity
                                float tmp_vx = parts[np].Vx;
                                float tmp_vy = parts[np].Vy;
                                parts[np] = currPart;
                                parts[np].Vx = tmp_vx;
                                parts[np].Vy = tmp_vy;
                            }
                            else
                                parts[np] = currPart;

                            parts[np].X = (float) (x + rx);
                            parts[np].Y = (float) (y + ry);

                            // Restore correct FIGH tmp
                            if (parts[np].Type == Pt.FIGH)
                                parts[np].Tmp = fighTmp;

                            currPart = default;
                            break;
                        }
                    }
                }
            }
        }
        if (fe != 0)
        {
            var orbd = new int[] {0, 0, 0, 0}; //Orbital distances
            var orbl = new int[] {0, 0, 0, 0}; //Orbital locations
            if (sim.Parts[i].Life == 0) parts[i].Life = (int) sim.Random.Gen();
            if (sim.Parts[i].Ctype == 0) parts[i].Ctype = (int) sim.Random.Gen();
            GetOrbits(parts[i].Life, parts[i].Ctype, orbd, orbl);
            for (var r = 0; r < 4; r++)
            {
                if (orbd[r] < 254)
                {
                    orbd[r] += 16;
                    if (orbd[r] > 254) {
                        orbd[r] = 0;
                        orbl[r] = sim.Random.Between(0, 254);
                    }
                    else
                    {
                        orbl[r] += 1;
                        orbl[r] = orbl[r] % 255;
                    }
                }
                else
                {
                    orbd[r] = 0;
                    orbl[r] = sim.Random.Between(0, 254);
                }
            }
            SetOrbits(ref parts[i].Life, ref parts[i].Ctype, orbd, orbl);
        }
        else
        {
            parts[i].Life = 0;
            parts[i].Ctype = 0;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.FireAlpha = 8;
        look.FireRed = 0;
        look.FireGreen = 0;
        look.FireBlue = 255;
        look.Mode |= PixelMode.DebugLines;
        look.Mode |= PixelMode.GravityOut;
        look.Mode &= ~PixelMode.All;
        look.Mode |= PixelMode.Add;
    }
}
