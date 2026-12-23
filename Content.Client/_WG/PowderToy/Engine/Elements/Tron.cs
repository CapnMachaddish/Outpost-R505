// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/TRON.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Tron
{
    public static PowderElement Define() => new()
    {
        Name = "TRON",
        Colour = 0xA9FF00,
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
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 40,
        Properties = Props.Solid | Props.LifeDec | Props.LifeKill,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Temp = 0.0f,
        },
    };

    /* TRON element is meant to resemble a tron bike (or worm) moving around and trying to avoid obstacles itself.
    * It has four direction each turn to choose from, 0 (left) 1 (up) 2 (right) 3 (down).
    * Each turn has a small random chance to randomly turn one way (so it doesn't do the exact same thing in a large room)
    * If the place it wants to move isn't a barrier, it will try and 'see' in front of itself to determine its safety.
    * For now the tron can only see its own body length in pixels ahead of itself (and around corners)
    * - - - - - - - - - -
    * - - - - + - - - - -
    * - - - + + + - - - -
    * - - +<--+-->+ - - -
    * - +<----+---->+ - -
    * - - - - H - - - - -
    * Where H is the head with tail length 4, it checks the + area to see if it can hit any of the edges, then it is called safe, or picks the biggest area if none safe.
    * .tmp bit values: 1st head, 2nd no tail growth, 3rd wait flag, 4th Nodie, 5th Dying, 6th & 7th is direction, 8th - 16th hue, 17th Norandom
    * .tmp2 is tail length (gets longer every few hundred frames)
    * .life is the timer that kills the end of the tail (the head uses life for how often it grows longer)
    * .ctype Contains the colour, lost on save, regenerated using hue tmp (bits 7 - 16)
    */

    private const int TronHead = 0x00000001;
    private const int TronNogrow = 0x00000002;
    private const int TronWait = 0x00000004; //it was just created, so WAIT a frame
    private const int TronNodie = 0x00000008;
    private const int TronDeath = 0x00000010; //Crashed, now dying
    private const int TronNorandom = 0x00010000;
    private static readonly int[] TronRx = {-1, 0, 1, 0};
    private static readonly int[] TronRy = { 0, -1, 0, 1};

    public static uint[] MakeTronColors()
    {
        var colours = new uint[32];
        int i;
        int r = 0, g = 0, b = 0;
        for (i = 0; i < 32; i++)
        {
            // funny almost-bug: if (i<<4) > 360(ish), HSV_to_RGB does nothing with r/g/b,
            // but since the variables are reused across iterations of the loop, they will still have sane values
            HsvToRgb(i << 4, 255, 255, ref r, ref g, ref b);
            colours[i] = (uint) (r << 16 | g << 8 | b);
        }
        return colours;
    }
    private static readonly uint[] TronColours = MakeTronColors();

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        if ((parts[i].Tmp & TronWait) != 0)
        {
            parts[i].Tmp &= ~TronWait;
            return false;
        }
        if ((parts[i].Tmp & TronHead) != 0)
        {
            int firstdircheck = 0, seconddir = 0, seconddircheck = 0, lastdir = 0, lastdircheck = 0;
            int direction = parts[i].Tmp >> 5 & 0x3;
            int originaldir = direction;

            //random turn
            int random = sim.Random.Between(0, 339);
            if ((random == 1 || random == 3) && (parts[i].Tmp & TronNorandom) == 0)
            {
                //randomly turn left(3) or right(1)
                direction = (direction + random) % 4;
            }

            //check in front
            //do sight check
            firstdircheck = Trymovetron(sim, x, y, direction, i, parts[i].Tmp2);
            if (firstdircheck < parts[i].Tmp2)
            {
                if ((parts[i].Tmp & TronNorandom) != 0)
                {
                    seconddir = (direction + 1) % 4;
                    lastdir = (direction + 3) % 4;
                }
                else if (originaldir != direction) //if we just tried a random turn, don't pick random again
                {
                    seconddir = originaldir;
                    lastdir = (direction + 2) % 4;
                }
                else
                {
                    seconddir = (direction + (sim.Random.Between(0, 1) * 2) + 1) % 4;
                    lastdir = (seconddir + 2) % 4;
                }
                seconddircheck = Trymovetron(sim, x, y, seconddir, i, parts[i].Tmp2);
                lastdircheck = Trymovetron(sim, x, y, lastdir, i, parts[i].Tmp2);
            }
            //find the best move
            if (seconddircheck > firstdircheck)
                direction = seconddir;
            if (lastdircheck > seconddircheck && lastdircheck > firstdircheck)
                direction = lastdir;
            //now try making new head, even if it fails
            if (NewTronhead(sim, x + TronRx[direction], y + TronRy[direction], i, direction) == -1)
            {
                //ohgod crash
                parts[i].Tmp |= TronDeath;
                //trigger tail death for TRON_NODIE, or is that mode even needed? just set a high tail length(but it still won't start dying when it crashes)
            }

            //set own life and clear .tmp (it dies if it can't move anyway)
            parts[i].Life = parts[i].Tmp2;
            parts[i].Tmp &= parts[i].Tmp & 0xF818;
        }
        else // fade tail deco, or prevent tail from dying
        {
            if ((parts[i].Tmp & TronNodie) != 0)
                parts[i].Life++;
            //parts[i].dcolour =  clamp_flt((float)parts[i].life/(float)parts[i].tmp2,0,1.0f) << 24 |  parts[i].dcolour&0x00FFFFFF;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        uint col = TronColours[(cpart.Tmp & 0xF800) >> 11];
        if ((cpart.Tmp & TronHead) != 0)
            look.Mode |= PixelMode.Glow;
        look.Red = (int) ((col & 0xFF0000) >> 16);
        look.Green = (int) ((col & 0x00FF00) >> 8);
        look.Blue = (int) (col & 0x0000FF);
        if ((cpart.Tmp & TronDeath) != 0)
        {
            look.Mode |= PixelMode.FireAdd | PixelMode.Flare;
            look.FireRed = look.Red;
            look.FireGreen = look.Green;
            look.FireBlue = look.Blue;
            look.FireAlpha = 255;
        }
        if (cpart.Life < cpart.Tmp2 && (cpart.Tmp & TronHead) == 0)
        {
            look.Mode |= PixelMode.Blend;
            look.Mode &= ~PixelMode.Flat;
            look.Alpha = (int) ((((float) cpart.Life) / ((float) cpart.Tmp2)) * 255.0f);
        }
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        int randhue = sim.Random.Between(0, 359);
        int randomdir = sim.Random.Between(0, 3);
        // Set as a head and a direction
        sim.Parts[i].Tmp = 1 | (randomdir << 5) | (randhue << 7);
        // Tail
        sim.Parts[i].Tmp2 = 4;
        sim.Parts[i].Life = 5;
    }

    public static int NewTronhead(PowderSimulation sim, int x, int y, int i, int direction)
    {
        int np = sim.CreatePart(-1, x , y , Pt.TRON);
        if (np == -1)
            return -1;
        if (sim.Parts[i].Life >= 100) // increase tail length
        {
            if ((sim.Parts[i].Tmp & TronNogrow) == 0)
                sim.Parts[i].Tmp2++;
            sim.Parts[i].Life = 5;
        }
        //give new head our properties
        sim.Parts[np].Tmp = 1 | direction << 5 | (sim.Parts[i].Tmp & (TronNogrow | TronNodie | TronNorandom)) | (sim.Parts[i].Tmp & 0xF800);
        if (np > i)
            sim.Parts[np].Tmp |= TronWait;

        sim.Parts[np].Ctype = sim.Parts[i].Ctype;
        sim.Parts[np].Tmp2 = sim.Parts[i].Tmp2;
        sim.Parts[np].Life = sim.Parts[i].Life + 2;
        return 1;
    }

    public static int Trymovetron(PowderSimulation sim, int x, int y, int dir, int i, int len)
    {
        int k, j, r, rx, ry, tx, ty, count;
        count = 0;
        rx = x;
        ry = y;
        for (k = 1; k <= len; k++)
        {
            rx += TronRx[dir];
            ry += TronRy[dir];
            r = sim.Map[ry * XRes + rx];
            if (Canmovetron(sim, r, k - 1) && sim.Walls[ry / Cell * XCells + rx / Cell] == 0 && ry >= Cell && rx >= Cell && ry < YRes - Cell && rx < XRes - Cell)
            {
                count++;
                for (tx = rx - TronRy[dir] , ty = ry - TronRx[dir], j = 1; Abs(tx - rx) < (len - k) && Abs(ty - ry) < (len - k); tx -= TronRy[dir], ty -= TronRx[dir], j++)
                {
                    r = sim.Map[ty * XRes + tx];
                    if (Canmovetron(sim, r, j + k - 1) && sim.Walls[ty / Cell * XCells + tx / Cell] == 0 && ty >= Cell && tx >= Cell && ty < YRes - Cell && tx < XRes - Cell)
                    {
                        if (j == (len - k))//there is a safe path, so we can break out
                            return len + 1;
                        count++;
                    }
                    else //we hit a block so no need to check farther here
                        break;
                }
                for (tx = rx + TronRy[dir] , ty = ry + TronRx[dir], j = 1; Abs(tx - rx) < (len - k) && Abs(ty - ry) < (len - k); tx += TronRy[dir], ty += TronRx[dir], j++)
                {
                    r = sim.Map[ty * XRes + tx];
                    if (Canmovetron(sim, r, j + k - 1) && sim.Walls[ty / Cell * XCells + tx / Cell] == 0 && ty >= Cell && tx >= Cell && ty < YRes - Cell && tx < XRes - Cell)
                    {
                        if (j == (len - k))
                            return len + 1;
                        count++;
                    }
                    else
                        break;
                }
            }
            else //a block infront, no need to continue
                break;
        }
        return count;
    }

    public static bool Canmovetron(PowderSimulation sim, int r, int len)
    {
        var elements = sim.Elements;
        if (r == 0 || (Typ(r) == Pt.SWCH && sim.Parts[Id(r)].Life >= 10) || (Typ(r) == Pt.INVIS && sim.Parts[Id(r)].Tmp2 == 1))
            return true;
        if ((((elements[Typ(r)].Properties & Props.LifeKillDec) != 0 && sim.Parts[Id(r)].Life > 0) || ((elements[Typ(r)].Properties & Props.LifeKill) != 0 && (elements[Typ(r)].Properties & Props.LifeDec) != 0)) && sim.Parts[Id(r)].Life < len)
            return true;
        return false;
    }
}
