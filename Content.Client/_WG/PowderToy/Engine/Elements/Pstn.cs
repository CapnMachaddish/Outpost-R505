// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PSTN.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Pstn
{
    public static PowderElement Define() => new()
    {
        Name = "PSTN",
        Colour = 0xAA9999,
        MenuVisible = true,
        MenuSection = PowderMenu.Force,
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
        HeatConduct = 0,
        Properties = Props.Solid,
        CarriesTypeIn = 1U << FieldCtype,
        Update = Update,
        Graphics = Graphics,
        CtypeDraw = CtypeDraw,
        Default =
        {
            Temp = 10.0f + 273.15f,
        },
    };

    private const int PistonInactive = 0x00;
    private const int PistonRetract = 0x01;
    private const int PistonExtend = 0x02;
    private const int MaxFrame = 0x0F;
    private const int DefaultLimit = 0x1F;
    private const int DefaultArmLimit = 0xFF;
    // tmp3 as a bitfield
    private const int FlagExtObstacle = 0x01; // xxx1 : Don't extend if blocked by obstacles
    private const int FlagExtArmlimit = 0x02; // xx1x : Don't extend if blocked by arm limit
    private const int FlagRetObstacle = 0x04; // x1xx : Don't retract if frme hinders movement
    private const int FlagRetTooshort = 0x08; // 1xxx : Don't retract if arm is shorter than retraction length

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Life != 0)
            return false;
        int maxSize = parts[i].Tmp != 0 ? parts[i].Tmp : DefaultLimit;
        int armLimit = parts[i].Tmp2 != 0 ? parts[i].Tmp2 : DefaultArmLimit;
        int state = PistonInactive;

        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if ((rx != 0 || ry != 0) && (rx == 0 || ry == 0))
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.SPRK && parts[Id(r)].Life == 3)
                    {
                        if (parts[Id(r)].Ctype == Pt.PSCN)
                            state = PistonExtend;
                        else
                            state = PistonRetract;
                    }
                }
            }
        }

        if (state == PistonExtend || state == PistonRetract)
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if ((rx != 0 || ry != 0) && (rx == 0 || ry == 0))
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        if (Typ(r) == Pt.PSTN && parts[Id(r)].Life == 0)
                        {
                            bool movedPiston = false;
                            bool foundEnd = false;
                            int pistonEndX = 0, pistonEndY = 0;
                            int pistonCount = -1;// number of PSTN particles minus 1
                            int armCount = 0;
                            int directionX = rx;
                            int directionY = ry;
                            int nxi = directionX, nyi = directionY;
                            for (int nxx = 0, nyy = 0; ; nyy += nyi, nxx += nxi)
                            {
                                if (!(x + nxx < XRes && y + nyy < YRes && x + nxx >= 0 && y + nyy >= 0))
                                {
                                    break;
                                }
                                r = pmap[(y + nyy) * XRes + x + nxx];
                                if (Typ(r) == Pt.PSTN)
                                {
                                    if (parts[Id(r)].Life != 0)
                                        armCount++;
                                    else if (armCount != 0)
                                    {
                                        pistonEndX = x + nxx;
                                        pistonEndY = y + nyy;
                                        foundEnd = true;
                                        break;
                                    }
                                    else
                                    {
                                        pistonCount += (int) Math.Floor((parts[Id(r)].Temp - 268.15f) / 10);// How many tens of degrees above 0 C, rounded to nearest ten degrees. Can be negative.
                                    }
                                }
                                else if (nxx == 0 && nyy == 0)
                                {
                                    // compatibility with BAD THINGS: starting PSTN layered underneath other particles
                                    // (in v90, it started scanning from the neighbouring particle, so could not break out of loop at offset=(0,0))
                                    pistonCount += (int) Math.Floor((parts[i].Temp - 268.15f) / 10);
                                    continue;
                                }
                                else
                                {
                                    pistonEndX = x + nxx;
                                    pistonEndY = y + nyy;
                                    foundEnd = true;
                                    break;
                                }
                            }
                            if (foundEnd)
                            {
                                if (state == PistonExtend)
                                {
                                    if (armCount + pistonCount > armLimit)
                                    {
                                        // If extending piston would exceed the armLimit, skip extension entirely
                                        if ((parts[i].Tmp3 & FlagExtArmlimit) != 0)
                                            continue;
                                        pistonCount = armLimit - armCount;
                                    }
                                    if (pistonCount > 0)
                                    {
                                        bool cancelOnObstacle = (parts[i].Tmp3 & FlagExtObstacle) != 0;
                                        int newSpace = MoveStack(sim, pistonEndX, pistonEndY, directionX, directionY, maxSize, pistonCount, false, parts[i].Ctype, true, 0, cancelOnObstacle);
                                        if (newSpace != 0)
                                        {
                                            // Create new piston section
                                            for (int j = 0; j < newSpace; j++)
                                            {
                                                int nr = sim.CreatePart(-3, pistonEndX + (nxi * j), pistonEndY + (nyi * j), Pt.PSTN);
                                                if (nr > -1)
                                                {
                                                    parts[nr].Life = 1;
                                                    if (parts[i].Dcolour != 0)
                                                    {
                                                        int colour = (int) parts[i].Dcolour;
                                                        parts[nr].Dcolour = (uint) (((uint) colour & 0xFF000000) | (uint) Max((colour & 0xFF0000) - 0x3C0000, 0)
                                                                | (uint) Max((colour & 0xFF00) - 0x3C00, 0) | (uint) Max((colour & 0xFF) - 0x3C, 0));
                                                    }
                                                }
                                            }
                                            movedPiston = true;
                                        }
                                    }
                                }
                                else if (state == PistonRetract)
                                {
                                    if (pistonCount > armCount)
                                    {
                                        // Arm too short to retract the full amount
                                        if ((parts[i].Tmp3 & FlagRetTooshort) != 0)
                                            continue;
                                        pistonCount = armCount;
                                    }

                                    if (armCount != 0 && pistonCount > 0)
                                    {
                                        bool cancelOnObstacle = (parts[i].Tmp3 & FlagRetObstacle) != 0; // Only retract if no obstacles hinder frme movement
                                        MoveStack(sim, pistonEndX, pistonEndY, directionX, directionY,
                                            maxSize, pistonCount, true, parts[i].Ctype, true, 0, cancelOnObstacle);
                                        movedPiston = true;
                                    }
                                }
                            }
                            if (movedPiston)
                                return false;
                        }
                    }
                }
            }
        }
        return false;
    }

    public static StackData CanMoveStack(PowderSimulation sim, int stackX, int stackY, int directionX, int directionY, int maxSize, int amount, bool retract, int block)
    {
        int posX, posY, spaces = 0, currentPos = 0;
        if (amount <= 0)
            return new StackData(0, 0);
        for (posX = stackX, posY = stackY; currentPos < maxSize + amount && currentPos < XRes - 1; posX += directionX, posY += directionY)
        {
            if (!(posX < XRes && posY < YRes && posX >= 0 && posY >= 0))
                break;

            int r = sim.Map[posY * XRes + posX];
            if (sim.IsWallBlocking(posX, posY, 0) || (block != 0 && Typ(r) == block))
                return new StackData(currentPos - spaces, spaces);
            if (r == 0)
            {
                spaces++;
                sim.PistonParts[currentPos++] = -1;
                if (spaces >= amount)
                    break;
            }
            else
            {
                if (currentPos - spaces < maxSize && (!retract || (Typ(r) == Pt.FRME && posX == stackX && posY == stackY)))
                    sim.PistonParts[currentPos++] = Id(r);
                else
                    return new StackData(currentPos - spaces, spaces);
            }
        }
        return new StackData(currentPos - spaces, spaces);
    }

    public static int MoveStack(PowderSimulation sim, int stackX, int stackY, int directionX, int directionY, int maxSize, int amount, bool retract, int block, bool sticky, int callDepth, bool cancelOnObstacle)
    {
        int posX, posY, r;
        r = sim.Map[stackY * XRes + stackX];
        if (callDepth == 0 && Typ(r) == Pt.FRME)
        {
            int newY = (!(directionX == 0)) ? 1 : 0, newX = (!(directionY == 0)) ? 1 : 0;
            int realDirectionX = retract ? -directionX : directionX;
            int realDirectionY = retract ? -directionY : directionY;
            int maxRight = MaxFrame, maxLeft = MaxFrame;

            //check if we can push all the FRME
            for (int c = retract ? 1 : 0; c < MaxFrame; c++)
            {
                posY = stackY + (c * newY);
                posX = stackX + (c * newX);
                if (posX < XRes && posY < YRes && posX >= 0 && posY >= 0 && Typ(sim.Map[posY * XRes + posX]) == Pt.FRME)
                {
                    int spaces = CanMoveStack(sim, posX, posY, realDirectionX, realDirectionY, maxSize, amount, retract, block).Spaces;
                    if (spaces < amount)
                    {
                        // Obstacle encountered, tmp3 flags are set such that shortened movement is not allowed, abort before moving anything
                        if (cancelOnObstacle)
                            return 0;
                        amount = spaces;
                    }
                }
                else
                {
                    maxRight = c;
                    break;
                }
            }
            for (int c = 1; c < MaxFrame; c++)
            {
                posY = stackY - (c * newY);
                posX = stackX - (c * newX);
                if (posX < XRes && posY < YRes && posX >= 0 && posY >= 0 && Typ(sim.Map[posY * XRes + posX]) == Pt.FRME)
                {
                    int spaces = CanMoveStack(sim, posX, posY, realDirectionX, realDirectionY, maxSize, amount, retract, block).Spaces;
                    if (spaces < amount)
                    {
                        // Obstacle encountered, tmp3 flags are set such that shortened movement is not allowed, abort before moving anything
                        if (cancelOnObstacle)
                            return 0;
                        amount = spaces;
                    }
                }
                else
                {
                    maxLeft = c;
                    break;
                }
            }

            //If the piston is pushing frame, iterate out from the centre to the edge and push everything resting on frame
            for (int c = 1; c < maxRight; c++)
            {
                posY = stackY + (c * newY);
                posX = stackX + (c * newX);
                MoveStack(sim, posX, posY, directionX, directionY, maxSize, amount, retract, block, sim.Parts[Id(sim.Map[posY * XRes + posX])].Tmp == 0, 1, cancelOnObstacle);
            }
            for (int c = 1; c < maxLeft; c++)
            {
                posY = stackY - (c * newY);
                posX = stackX - (c * newX);
                MoveStack(sim, posX, posY, directionX, directionY, maxSize, amount, retract, block, sim.Parts[Id(sim.Map[posY * XRes + posX])].Tmp == 0, 1, cancelOnObstacle);
            }

            //Remove arm section if retracting with FRME
            if (retract)
                for (int j = 1; j <= amount; j++)
                    sim.KillPart(Id(sim.Map[(stackY + (directionY * -j)) * XRes + stackX + (directionX * -j)]));
            return MoveStack(sim, stackX, stackY, directionX, directionY, maxSize, amount, retract, block, sim.Parts[Id(sim.Map[stackY * XRes + stackX])].Tmp == 0, 1, cancelOnObstacle);
        }
        if (retract)
        {
            bool foundParts = false;
            //Remove arm section if retracting without FRME
            if (callDepth == 0)
                for (int j = 1; j <= amount; j++)
                    sim.KillPart(Id(sim.Map[(stackY + (directionY * -j)) * XRes + stackX + (directionX * -j)]));
            int currentPos = 0;
            for (posX = stackX, posY = stackY; currentPos < maxSize && currentPos < XRes - 1; posX += directionX, posY += directionY)
            {
                if (!(posX < XRes && posY < YRes && posX >= 0 && posY >= 0))
                {
                    break;
                }
                r = sim.Map[posY * XRes + posX];
                if (r == 0 || Typ(r) == block || (!sticky && Typ(r) != Pt.FRME))
                {
                    break;
                }
                else
                {
                    foundParts = true;
                    sim.PistonParts[currentPos++] = Id(r);
                }
            }
            if (foundParts)
            {
                //Move particles
                for (int j = 0; j < currentPos; j++)
                {
                    int jP = sim.PistonParts[j];
                    int srcX = (int) (sim.Parts[jP].X + 0.5f), srcY = (int) (sim.Parts[jP].Y + 0.5f);
                    int destX = srcX - directionX * amount, destY = srcY - directionY * amount;
                    sim.SetMap(srcX, srcY, 0);
                    sim.Parts[jP].X = (float) destX;
                    sim.Parts[jP].Y = (float) destY;
                    sim.SetMap(destX, destY, MapEntry(jP, sim.Parts[jP].Type));
                }
                return amount;
            }
        }
        else
        {
            StackData stackData = CanMoveStack(sim, stackX, stackY, directionX, directionY, maxSize, amount, retract, block);
            int currentPos = stackData.Pushed + stackData.Spaces;
            if (currentPos != 0)
            {
                //Move particles
                int possibleMovement = 0;
                for (int j = currentPos - 1; j >= 0; j--)
                {
                    int jP = sim.PistonParts[j];
                    if (jP < 0)
                    {
                        possibleMovement++;
                        continue;
                    }
                    if (possibleMovement == 0)
                        continue;
                    int srcX = (int) (sim.Parts[jP].X + 0.5f), srcY = (int) (sim.Parts[jP].Y + 0.5f);
                    int destX = srcX + directionX * possibleMovement, destY = srcY + directionY * possibleMovement;
                    sim.SetMap(srcX, srcY, 0);
                    sim.Parts[jP].X = (float) destX;
                    sim.Parts[jP].Y = (float) destY;
                    sim.SetMap(destX, destY, MapEntry(jP, sim.Parts[jP].Type));
                }
                return possibleMovement;
            }
        }
        return 0;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Life != 0)
        {
            look.Red -= 60;
            look.Green -= 60;
        }
    }

    public static bool CtypeDraw(PowderSimulation sim, int i, int t, int v)
    {
        if (t == Pt.FRME)
        {
            return false;
        }
        return PowderElements.BasicCtypeDraw(sim, i, t, v);
    }
}
