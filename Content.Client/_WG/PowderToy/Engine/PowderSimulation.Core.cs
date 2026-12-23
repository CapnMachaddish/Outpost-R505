// Ported from The Powder Toy (GPL-3.0), src/simulation/Simulation.cpp. See LICENSE.txt.

using System.Numerics;
using System.Runtime.CompilerServices;
using Content.Client._WG.PowderToy.Engine.Elements;
using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;
using static Content.Client._WG.PowderToy.Engine.PowderTables;

namespace Content.Client._WG.PowderToy.Engine;

public sealed partial class PowderSimulation
{
    private void InitCanMove()
    {
        var elements = Elements;
        int movingType, destinationType;
        // can_move[moving type][type at destination]
        //  0 = No move/Bounce
        //  1 = Swap
        //  2 = Both particles occupy the same space.
        //  3 = Varies, go run some extra checks

        //particles that don't exist shouldn't move...
        for (destinationType = 0; destinationType < ElementCount; destinationType++)
            CanMove[0 * ElementCount + destinationType] = 0;

        //initialize everything else to swapping by default
        for (movingType = 1; movingType < ElementCount; movingType++)
            for (destinationType = 0; destinationType < ElementCount; destinationType++)
                CanMove[movingType * ElementCount + destinationType] = 1;

        //photons go through everything by default
        for (destinationType = 1; destinationType < ElementCount; destinationType++)
            CanMove[Pt.PHOT * ElementCount + destinationType] = 2;

        for (movingType = 1; movingType < ElementCount; movingType++)
        {
            for (destinationType = 1; destinationType < ElementCount; destinationType++)
            {
                //weight check, also prevents particles of same type displacing each other
                if (elements[movingType].Weight <= elements[destinationType].Weight || destinationType == Pt.GEL)
                    CanMove[movingType * ElementCount + destinationType] = 0;

                //other checks for NEUT and energy particles
                if (movingType == Pt.NEUT && (elements[destinationType].Properties & Props.NeutronPass) != 0)
                    CanMove[movingType * ElementCount + destinationType] = 2;
                if (movingType == Pt.NEUT && (elements[destinationType].Properties & Props.NeutronAbsorb) != 0)
                    CanMove[movingType * ElementCount + destinationType] = 1;
                if (movingType == Pt.NEUT && (elements[destinationType].Properties & Props.NeutronPenetrate) != 0)
                    CanMove[movingType * ElementCount + destinationType] = 1;
                if (destinationType == Pt.NEUT && (elements[movingType].Properties & Props.NeutronPenetrate) != 0)
                    CanMove[movingType * ElementCount + destinationType] = 0;
                if ((elements[movingType].Properties & Props.Energy) != 0 && (elements[destinationType].Properties & Props.Energy) != 0)
                    CanMove[movingType * ElementCount + destinationType] = 2;
            }
        }
        for (destinationType = 0; destinationType < ElementCount; destinationType++)
        {
            //set what stickmen can move through
            int stkm_move = 0;
            if ((elements[destinationType].Properties & (Props.Liquid | Props.Gas)) != 0)
                stkm_move = 2;
            if (destinationType == 0 || destinationType == Pt.PRTO || destinationType == Pt.SPAWN || destinationType == Pt.SPAWN2)
                stkm_move = 2;
            CanMove[Pt.STKM * ElementCount + destinationType] = (byte) stkm_move;
            CanMove[Pt.STKM2 * ElementCount + destinationType] = (byte) stkm_move;
            CanMove[Pt.FIGH * ElementCount + destinationType] = (byte) stkm_move;

            //spark shouldn't move
            CanMove[Pt.SPRK * ElementCount + destinationType] = 0;
        }
        for (movingType = 1; movingType < ElementCount; movingType++)
        {
            //everything "swaps" with VACU and BHOL to make them eat things
            CanMove[movingType * ElementCount + Pt.BHOL] = 1;
            CanMove[movingType * ElementCount + Pt.NBHL] = 1;
            //nothing goes through stickmen
            CanMove[movingType * ElementCount + Pt.STKM] = 0;
            CanMove[movingType * ElementCount + Pt.STKM2] = 0;
            CanMove[movingType * ElementCount + Pt.FIGH] = 0;
            //INVS behaviour varies with pressure
            CanMove[movingType * ElementCount + Pt.INVIS] = 3;
            //stop CNCT from being displaced by other particles
            CanMove[movingType * ElementCount + Pt.CNCT] = 0;
            //VOID and PVOD behaviour varies with powered state and ctype
            CanMove[movingType * ElementCount + Pt.PVOD] = 3;
            CanMove[movingType * ElementCount + Pt.VOID] = 3;
            //nothing moves through EMBR (not sure why, but it's killed when it touches anything)
            CanMove[movingType * ElementCount + Pt.EMBR] = 0;
            CanMove[Pt.EMBR * ElementCount + movingType] = 0;
            //Energy particles move through VIBR and BVBR, so it can absorb them
            if ((elements[movingType].Properties & Props.Energy) != 0)
            {
                CanMove[movingType * ElementCount + Pt.VIBR] = 1;
                CanMove[movingType * ElementCount + Pt.BVBR] = 1;
            }

            //SAWD cannot be displaced by other powders
            if ((elements[movingType].Properties & Props.Powder) != 0)
                CanMove[movingType * ElementCount + Pt.SAWD] = 0;
        }

        for (destinationType = 0; destinationType < ElementCount; destinationType++)
        {
            //a list of lots of things PHOT can move through
            if ((elements[destinationType].Properties & Props.PhotonPass) != 0)
                CanMove[Pt.PHOT * ElementCount + destinationType] = 2;

            //Things PROT and GRVT cannot move through
            if (destinationType != Pt.DMND && destinationType != Pt.INSL && destinationType != Pt.VOID && destinationType != Pt.PVOD && destinationType != Pt.VIBR && destinationType != Pt.BVBR && destinationType != Pt.PRTI && destinationType != Pt.PRTO)
            {
                CanMove[Pt.PROT * ElementCount + destinationType] = 2;
                CanMove[Pt.GRVT * ElementCount + destinationType] = 2;
            }
        }

        //other special cases that weren't covered above
        CanMove[Pt.DEST * ElementCount + Pt.DMND] = 0;
        CanMove[Pt.DEST * ElementCount + Pt.CLNE] = 0;
        CanMove[Pt.DEST * ElementCount + Pt.PCLN] = 0;
        CanMove[Pt.DEST * ElementCount + Pt.BCLN] = 0;
        CanMove[Pt.DEST * ElementCount + Pt.PBCN] = 0;
        CanMove[Pt.DEST * ElementCount + Pt.ROCK] = 0;

        CanMove[Pt.NEUT * ElementCount + Pt.INVIS] = 2;
        CanMove[Pt.ELEC * ElementCount + Pt.LCRY] = 2;
        CanMove[Pt.ELEC * ElementCount + Pt.EXOT] = 2;
        CanMove[Pt.ELEC * ElementCount + Pt.GLOW] = 2;
        CanMove[Pt.PHOT * ElementCount + Pt.LCRY] = 3; //varies according to LCRY life
        CanMove[Pt.PHOT * ElementCount + Pt.GPMP] = 3;

        CanMove[Pt.PHOT * ElementCount + Pt.BIZR] = 2;
        CanMove[Pt.ELEC * ElementCount + Pt.BIZR] = 2;
        CanMove[Pt.PHOT * ElementCount + Pt.BIZRG] = 2;
        CanMove[Pt.ELEC * ElementCount + Pt.BIZRG] = 2;
        CanMove[Pt.PHOT * ElementCount + Pt.BIZRS] = 2;
        CanMove[Pt.ELEC * ElementCount + Pt.BIZRS] = 2;
        CanMove[Pt.BIZR * ElementCount + Pt.FILT] = 2;
        CanMove[Pt.BIZRG * ElementCount + Pt.FILT] = 2;

        CanMove[Pt.ANAR * ElementCount + Pt.WHOL] = 1; //WHOL eats ANAR
        CanMove[Pt.ANAR * ElementCount + Pt.NWHL] = 1;
        CanMove[Pt.ELEC * ElementCount + Pt.DEUT] = 1;
        CanMove[Pt.THDR * ElementCount + Pt.THDR] = 2;
        CanMove[Pt.EMBR * ElementCount + Pt.EMBR] = 2;
        CanMove[Pt.TRON * ElementCount + Pt.SWCH] = 3;
        CanMove[Pt.ELEC * ElementCount + Pt.RSST] = 2;
        CanMove[Pt.ELEC * ElementCount + Pt.RSSS] = 2;

        // Special cases for stickmen
        foreach (var sm in new[] {Pt.STKM, Pt.STKM2, Pt.FIGH })
        {
            CanMove[sm * ElementCount + Pt.EMBR] = 2;
            CanMove[sm * ElementCount + Pt.LIGH] = 2;
            CanMove[sm * ElementCount + Pt.VIBR] = 0;
            CanMove[sm * ElementCount + Pt.BVBR] = 0;
            CanMove[sm * ElementCount + Pt.BHOL] = 0;
            CanMove[sm * ElementCount + Pt.NBHL] = 0;
            CanMove[sm * ElementCount + Pt.VOID] = 0;
            CanMove[sm * ElementCount + Pt.PVOD] = 0;
        }
    }

    private bool FloodFillPmapCheck(int x, int y, int type)
    {
        var elements = Elements;
        if (type == 0)
            return Map[y * XRes + x] == 0 && Photons[y * XRes + x] == 0;
        if ((elements[type].Properties & Props.Energy) != 0)
            return Typ(Photons[y * XRes + x]) == type;
        else
            return Typ(Map[y * XRes + x]) == type;
    }

    public bool FloodTmp(int x, int y, int value)
    {
        int r = Map[y * XRes + x];
        if (r == 0)
            r = Photons[y * XRes + x];
        if (r == 0)
            return false;
        int parttype = Typ(r);
        Array.Clear(_visited);
        _coords.Clear();
        _coords.Push(x, y);
        do
        {
            _coords.Pop(out x, out y);
            int x1 = x, x2 = x;
            while (x1 >= Cell && FloodFillPmapCheck(x1 - 1, y, parttype) && !_visited[y * XRes + x1 - 1])
                x1--;
            while (x2 < XRes - Cell && FloodFillPmapCheck(x2 + 1, y, parttype) && !_visited[y * XRes + x2 + 1])
                x2++;
            for (x = x1; x <= x2; x++)
            {
                int i = Map[y * XRes + x];
                if (i == 0)
                    i = Photons[y * XRes + x];
                if (i == 0)
                    continue;
                Parts[Id(i)].Tmp = value;
                _visited[y * XRes + x] = true;
            }
            if (y >= Cell + 1)
                for (x = x1; x <= x2; x++)
                    if (FloodFillPmapCheck(x, y - 1, parttype) && !_visited[(y - 1) * XRes + x])
                        _coords.Push(x, y - 1);
            if (y < YRes - Cell - 1)
                for (x = x1; x <= x2; x++)
                    if (FloodFillPmapCheck(x, y + 1, parttype) && !_visited[(y + 1) * XRes + x])
                        _coords.Push(x, y + 1);
        } while (_coords.Count > 0);
        return true;
    }

    public int FloodINST(int x, int y)
    {
        int x1, x2;
        int created_something = 0;

        bool IsSparkableInst(int x, int y)
        {
            return Typ(Map[y * XRes + x]) == Pt.INST && Parts[Id(Map[y * XRes + x])].Life == 0;
        }

        bool IsInst(int x, int y)
        {
            return Typ(Map[y * XRes + x]) == Pt.INST || (Typ(Map[y * XRes + x]) == Pt.SPRK && Parts[Id(Map[y * XRes + x])].Ctype == Pt.INST);
        }

        if (!IsSparkableInst(x, y))
            return 1;

        _coords.Clear();

        _coords.Push(x, y);

        do
        {
            _coords.Pop(out x, out y);
            x1 = x2 = x;
            // go left as far as possible
            while (x1 >= Cell && IsSparkableInst(x1 - 1, y))
            {
                x1--;
            }
            // go right as far as possible
            while (x2 < XRes - Cell && IsSparkableInst(x2 + 1, y))
            {
                x2++;
            }
            // fill span
            for (x = x1; x <= x2; x++)
            {
                if (CreatePart(-1, x, y, Pt.SPRK) >= 0)
                    created_something = 1;
            }

            // add vertically adjacent pixels to stack
            // (wire crossing for INST)
            if (y >= Cell + 1 && x1 == x2 &&
                IsInst(x1 - 1, y - 1) && IsInst(x1, y - 1) && IsInst(x1 + 1, y - 1) &&
                !IsInst(x1 - 1, y - 2) && IsInst(x1, y - 2) && !IsInst(x1 + 1, y - 2))
            {
                // travelling vertically up, skipping a horizontal line
                if (IsSparkableInst(x1, y - 2))
                {
                        _coords.Push(x1, y - 2);
                }
            }
            else if (y >= Cell + 1)
            {
                for (x = x1; x <= x2; x++)
                {
                    if (IsSparkableInst(x, y - 1))
                    {
                        if (x == x1 || x == x2 || y >= YRes - Cell - 1 || !IsInst(x, y + 1) || IsInst(x + 1, y + 1) || IsInst(x - 1, y + 1))
                        {
                            // if at the end of a horizontal section, or if it's a T junction or not a 1px wire crossing
                            _coords.Push(x, y - 1);
                        }
                    }
                }
            }

            if (y < YRes - Cell - 1 && x1 == x2 &&
                IsInst(x1 - 1, y + 1) && IsInst(x1, y + 1) && IsInst(x1 + 1, y + 1) &&
                !IsInst(x1 - 1, y + 2) && IsInst(x1, y + 2) && !IsInst(x1 + 1, y + 2))
            {
                // travelling vertically down, skipping a horizontal line
                if (IsSparkableInst(x1, y + 2))
                {
                    _coords.Push(x1, y + 2);
                }
            }
            else if (y < YRes - Cell - 1)
            {
                for (x = x1; x <= x2; x++)
                {
                    if (IsSparkableInst(x, y + 1))
                    {
                        if (x == x1 || x == x2 || y < 0 || !IsInst(x, y - 1) || IsInst(x + 1, y - 1) || IsInst(x - 1, y - 1))
                        {
                            // if at the end of a horizontal section, or if it's a T junction or not a 1px wire crossing
                            _coords.Push(x, y + 1);
                        }
                    }
                }
            }
        } while (_coords.Count > 0);

        return created_something;
    }

    public void CreateLine(int x1, int y1, int x2, int y2, int c)
    {
        bool reverseXY = Abs(y2 - y1) > Abs(x2 - x1);
        int x, y, dx, dy, sy;
        float e, de;
        int v = Id(c);
        c = Typ(c);
        if (reverseXY)
        {
            y = x1;
            x1 = y1;
            y1 = y;
            y = x2;
            x2 = y2;
            y2 = y;
        }
        if (x1 > x2)
        {
            y = x1;
            x1 = x2;
            x2 = y;
            y = y1;
            y1 = y2;
            y2 = y;
        }
        dx = x2 - x1;
        dy = Abs(y2 - y1);
        e = 0.0f;
        de = dx != 0 ? dy / (float) dx : 0.0f;
        y = y1;
        sy = (y1 < y2) ? 1 : -1;
        for (x = x1; x <= x2; x++)
        {
            if (reverseXY)
                CreatePart(-1, y, x, c, v);
            else
                CreatePart(-1, x, y, c, v);
            e += de;
            if (e >= 0.5f)
            {
                y += sy;
                if ((y1 < y2) ? (y <= y2) : (y >= y2))
                {
                    if (reverseXY)
                        CreatePart(-1, y, x, c, v);
                    else
                        CreatePart(-1, x, y, c, v);
                }
                e -= 1.0f;
            }
        }
    }

    private bool IsWire(int x, int y)
    {
        // The original reads outside the map here, just above or below it.
        if ((uint) (y * XCells + x) >= CellCount)
            return false;

        return Walls[y * XCells + x] == PowderWall.Detect || Walls[y * XCells + x] == PowderWall.Electric || Walls[y * XCells + x] == PowderWall.AllowLiquid || Walls[y * XCells + x] == PowderWall.Conductive || Walls[y * XCells + x] == PowderWall.AllowAllElectric || Walls[y * XCells + x] == PowderWall.ElectricHole || Walls[y * XCells + x] == PowderWall.Stasis;
    }

    private bool IsWireOff(int x, int y)
    {
        if ((uint) (y * XCells + x) >= CellCount)
            return false;

        return (Walls[y * XCells + x] == PowderWall.Detect || Walls[y * XCells + x] == PowderWall.Electric || Walls[y * XCells + x] == PowderWall.AllowLiquid || Walls[y * XCells + x] == PowderWall.Conductive || Walls[y * XCells + x] == PowderWall.AllowAllElectric || Walls[y * XCells + x] == PowderWall.ElectricHole || Walls[y * XCells + x] == PowderWall.Stasis) && WallPower[y * XCells + x] < 8;
    }

    private int GetWavelengthBin(ref int wm)
    {
        int i, w0, wM, r;

        if ((wm & 0x3FFFFFFF) == 0)
            return -1;

        w0 = BitOperations.TrailingZeroCount((uint) wm | 0xC0000000);
        wM = 31 - BitOperations.LeadingZeroCount((uint) (wm & 0x3FFFFFFF));

        if (wM - w0 < 5)
            return wM + w0;

        r = (int) Random.Gen();
        i = (r >> 1) % (wM - w0 - 4);
        i += w0;

        if ((r & 1) != 0)
        {
            wm &= 0x1F << i;
            return (i + 2) * 2;
        }
        else
        {
            wm &= 0xF << i;
            return (i + 2) * 2 - 1;
        }
    }

    public void SetEmap(int x, int y)
    {
        int x1, x2;

        if (!IsWireOff(x, y))
            return;

        // go left as far as possible
        x1 = x2 = x;
        while (x1 > 0)
        {
            if (!IsWireOff(x1 - 1, y))
                break;
            x1--;
        }
        while (x2 < XCells - 1)
        {
            if (!IsWireOff(x2 + 1, y))
                break;
            x2++;
        }

        // fill span
        for (x = x1; x <= x2; x++)
            WallPower[y * XCells + x] = 16;

        // fill children

        if (y > 1 && x1 == x2 &&
                IsWire(x1 - 1, y - 1) && IsWire(x1, y - 1) && IsWire(x1 + 1, y - 1) &&
                !IsWire(x1 - 1, y - 2) && IsWire(x1, y - 2) && !IsWire(x1 + 1, y - 2))
            SetEmap(x1, y - 2);
        else if (y > 0)
            for (x = x1; x <= x2; x++)
                if (IsWireOff(x, y - 1))
                {
                    if (x == x1 || x == x2 || y >= YCells - 1 ||
                            IsWire(x - 1, y - 1) || IsWire(x + 1, y - 1) ||
                            IsWire(x - 1, y + 1) || !IsWire(x, y + 1) || IsWire(x + 1, y + 1))
                        SetEmap(x, y - 1);
                }

        if (y < YCells - 2 && x1 == x2 &&
                IsWire(x1 - 1, y + 1) && IsWire(x1, y + 1) && IsWire(x1 + 1, y + 1) &&
                !IsWire(x1 - 1, y + 2) && IsWire(x1, y + 2) && !IsWire(x1 + 1, y + 2))
            SetEmap(x1, y + 2);
        else if (y < YCells - 1)
            for (x = x1; x <= x2; x++)
                if (IsWireOff(x, y + 1))
                {
                    if (x == x1 || x == x2 || y < 0 ||
                            IsWire(x - 1, y + 1) || IsWire(x + 1, y + 1) ||
                            IsWire(x - 1, y - 1) || !IsWire(x, y - 1) || IsWire(x + 1, y - 1))
                        SetEmap(x, y + 1);
                }
    }

    public int PartsAvg(int ci, int ni, int t)
    {
        if (t == Pt.INSL)//to keep electronics working
        {
            int pmr = Map[((int) (Parts[ci].Y + 0.5f) + (int) (Parts[ni].Y + 0.5f)) / 2 * XRes + ((int) (Parts[ci].X + 0.5f) + (int) (Parts[ni].X + 0.5f)) / 2];
            if (pmr != 0)
                return Parts[Id(pmr)].Type;
            else
                return Pt.NONE;
        }
        else
        {
            int pmr2 = Map[((int) ((Parts[ci].Y + Parts[ni].Y) / 2 + 0.5f)) * XRes + (int) ((Parts[ci].X + Parts[ni].X) / 2 + 0.5f)];//seems to be more accurate.
            if (pmr2 != 0)
            {
                if (Parts[Id(pmr2)].Type == t)
                    return t;
            }
            else
                return Pt.NONE;
        }
        return Pt.NONE;
    }

    public bool IsWallBlocking(int x, int y, int type)
    {
        var elements = Elements;
        if (Walls[y / Cell * XCells + x / Cell] != 0)
        {
            int wall = Walls[y / Cell * XCells + x / Cell];
            if (wall == PowderWall.AllowGas && (elements[type].Properties & Props.Gas) == 0)
                return true;
            else if (wall == PowderWall.AllowEnergy && ((elements[type].Properties & Props.Energy) == 0 || type == Pt.STKM || type == Pt.STKM2 || type == Pt.FIGH))
                return true;
            else if (wall == PowderWall.AllowLiquid && (elements[type].Properties & Props.Liquid) == 0)
                return true;
            else if (wall == PowderWall.AllowPowder && (elements[type].Properties & Props.Powder) == 0)
                return true;
            else if (wall == PowderWall.AllowAir || wall == PowderWall.Solid || wall == PowderWall.Conductive)
                return true;
            else if (wall == PowderWall.Electric && WallPower[y / Cell * XCells + x / Cell] == 0)
                return true;
            else if (wall == PowderWall.Detect && (elements[type].Properties & Props.Solid) != 0)
                return true;
        }
        return false;
    }

    public int EvalMove(int pt, int nx, int ny)
    {
        return EvalMove(pt, nx, ny, out _);
    }

    public int EvalMove(int pt, int nx, int ny, out int rr)
    {
        int r;
        int result;
        rr = 0;

        if (nx < 0 || ny < 0 || nx >= XRes || ny >= YRes)
            return 0;

        r = Map[ny * XRes + nx];
        if (r != 0)
            r = (r & ~MapMask) | Parts[Id(r)].Type;
        rr = r;
        if (pt >= ElementCount || Typ(r) >= ElementCount)
            return 0;
        var elements = Elements;
        result = CanMove[pt * ElementCount + Typ(r)];
        if (result == 3)
        {
            switch (Typ(r))
            {
            case Pt.LCRY:
                if (pt == Pt.PHOT)
                    result = (Parts[Id(r)].Life > 5) ? 2 : 0;
                break;
            case Pt.GPMP:
                if (pt == Pt.PHOT)
                    result = (Parts[Id(r)].Life < 10) ? 2 : 0;
                break;
            case Pt.INVIS:
            {
                float pressureResistance = 0.0f;
                if (Parts[Id(r)].Tmp > 0)
                    pressureResistance = (float) Parts[Id(r)].Tmp;
                else
                    pressureResistance = 4.0f;

                if (Air.Pressure[ny / Cell * XCells + nx / Cell] < -pressureResistance || Air.Pressure[ny / Cell * XCells + nx / Cell] > pressureResistance)
                    result = 2;
                else
                    result = 0;
                break;
            }
            case Pt.PVOD:
                if (Parts[Id(r)].Life == 10)
                {
                    if (Parts[Id(r)].Ctype == 0 || ((Parts[Id(r)].Ctype == pt) ? 1 : 0) != (Parts[Id(r)].Tmp & 1))
                        result = 1;
                    else
                        result = 0;
                }
                else result = 0;
                break;
            case Pt.VOID:
                if (Parts[Id(r)].Ctype == 0 || ((Parts[Id(r)].Ctype == pt) ? 1 : 0) != (Parts[Id(r)].Tmp & 1))
                    result = 1;
                else
                    result = 0;
                break;
            case Pt.SWCH:
                if (pt == Pt.TRON)
                {
                    if (Parts[Id(r)].Life >= 10)
                        return 2;
                    else
                        return 0;
                }
                break;
            default:
                // This should never happen
                // If it were to happen, try_move would interpret a 3 as a 1
                result = 1;
                break;
            }
        }
        if (Walls[ny / Cell * XCells + nx / Cell] != 0)
        {
            if (IsWallBlocking(nx, ny, pt))
                return 0;
            if (Walls[ny / Cell * XCells + nx / Cell] == PowderWall.ElectricHole && WallPower[ny / Cell * XCells + nx / Cell] == 0 && (elements[pt].Properties & Props.Solid) == 0 && (elements[Typ(r)].Properties & Props.Solid) == 0)
                return 2;
        }
        return result;
    }

    public int TryMove(int i, int x, int y, int nx, int ny)
    {
        int r, e;

        if (x == nx && y == ny)
            return 1;
        if (nx < 0 || ny < 0 || nx >= XRes || ny >= YRes)
            return 1;

        e = EvalMove(Parts[i].Type, nx, ny, out r);

        /* half-silvered mirror */
        if (e == 0 && Parts[i].Type == Pt.PHOT && ((Typ(r) == Pt.BMTL && Random.Chance(1, 2)) || Typ(Map[y * XRes + x]) == Pt.BMTL))
            e = 2;

        var elements = Elements;
        if (e == 0) //if no movement
        {
            int rt = Typ(r);
            if (rt == Pt.WOOD)
            {
                //@ WOOD -> SAWD
                float vel = (float) Sqrt(Pow(Parts[i].Vx, 2) + Pow(Parts[i].Vy, 2));
                if (vel > 5)
                    PartChangeType(Id(r), nx, ny, Pt.SAWD);
            }
            if ((elements[Parts[i].Type].Properties & Props.Energy) == 0)
                return 0;
            if (!Legacy && Parts[i].Type == Pt.PHOT && r != 0)//PHOT heat conduction
            {
                if (rt == Pt.COAL || rt == Pt.BCOL)
                    Parts[Id(r)].Temp = Parts[i].Temp;

                if (rt < ElementCount && !IsHeatInsulator(Parts[Id(r)]) && rt != Pt.FILT)
                    Parts[i].Temp = Parts[Id(r)].Temp = Restrict((Parts[Id(r)].Temp + Parts[i].Temp) / 2, MinTemp, MaxTemp);
            }
            else if ((Parts[i].Type == Pt.NEUT || Parts[i].Type == Pt.ELEC) && (rt == Pt.CLNE || rt == Pt.PCLN || rt == Pt.BCLN || rt == Pt.PBCN))
            {
                if (Parts[Id(r)].Ctype == 0)
                    Parts[Id(r)].Ctype = Parts[i].Type;
            }
            if (rt == Pt.PRTI && (elements[Parts[i].Type].Properties & Props.Energy) != 0)
            {
                int nnx, count;
                for (count = 0; count < 8; count++)
                {
                    if (Sign(x - nx) == Sign(PortalX[count]) && Sign(y - ny) == Sign(PortalY[count]))
                        break;
                }
                count = count % 8;
                Parts[Id(r)].Tmp = (int) ((Parts[Id(r)].Temp - 73.15f) / 100 + 1);
                if (Parts[Id(r)].Tmp >= Channels) Parts[Id(r)].Tmp = Channels - 1;
                else if (Parts[Id(r)].Tmp < 0) Parts[Id(r)].Tmp = 0;
                for ( nnx = 0; nnx < 80; nnx++)
                    if (Portals[Parts[Id(r)].Tmp, count, nnx].Type == 0)
                    {
                        Portals[Parts[Id(r)].Tmp, count, nnx] = Parts[i];
                        KillPart(i);
                        break;
                    }
            }
            return 0;
        }

        if (e == 2) //if occupy same space
        {
            switch (Parts[i].Type)
            {
            case Pt.PHOT:
            {
                switch (Typ(r))
                {
                case Pt.GLOW:
                    if (Parts[Id(r)].Life == 0 && Random.Chance(1, 30))
                    {
                        Parts[Id(r)].Life = 120;
                        CreateGainPhoton(i);
                    }
                    break;
                case Pt.FILT:
                    Parts[i].Ctype = Filt.InteractWavelengths(this, ref Parts[Id(r)], Parts[i].Ctype);
                    break;
                case Pt.C5:
                    if (Parts[Id(r)].Life > 0 && ((uint) (Parts[Id(r)].Ctype & Parts[i].Ctype) & 0xFFFFFFC0) != 0)
                    {
                        float vx = ((Parts[Id(r)].Tmp << 16) >> 16) / 255.0f;
                        float vy = (Parts[Id(r)].Tmp >> 16) / 255.0f;
                        float vn = Parts[i].Vx * Parts[i].Vx + Parts[i].Vy * Parts[i].Vy;
                        // if the resulting velocity would be 0, that would cause division by 0 inside the else
                        // shoot the photon off at a 90 degree angle instead (probably particle order dependent)
                        if (Parts[i].Vx + vx == 0 && Parts[i].Vy + vy == 0)
                        {
                            Parts[i].Vx = vy;
                            Parts[i].Vy = -vx;
                        }
                        else
                        {
                            Parts[i].Ctype = (Parts[Id(r)].Ctype & Parts[i].Ctype) >> 6;
                            // add momentum of photons to each other
                            Parts[i].Vx += vx;
                            Parts[i].Vy += vy;
                            // normalize velocity to original value
                            vn /= Parts[i].Vx * Parts[i].Vx + Parts[i].Vy * Parts[i].Vy;
                            vn = Sqrt(vn);
                            Parts[i].Vx *= vn;
                            Parts[i].Vy *= vn;
                        }
                        Parts[Id(r)].Life = 0;
                        Parts[Id(r)].Ctype = 0;
                    }
                    else if (Parts[Id(r)].Ctype == 0 && ((uint) Parts[i].Ctype & 0xFFFFFFC0) != 0)
                    {
                        Parts[Id(r)].Life = 1;
                        Parts[Id(r)].Ctype = Parts[i].Ctype;
                        Parts[Id(r)].Tmp = (int) ((uint) (0xFFFF & (int) (Parts[i].Vx * 255.0f)) | (0xFFFF0000 & (uint) ((int) (Parts[i].Vy * 16711680.0f))));
                        Parts[Id(r)].Tmp2 = (int) ((uint) (0xFFFF & (int) ((Parts[i].X - x) * 255.0f)) | (0xFFFF0000 & (uint) ((int) ((Parts[i].Y - y) * 16711680.0f))));
                        KillPart(i);
                    }
                    break;
                case Pt.INVIS:
                {
                    float pressureResistance = 0.0f;
                    pressureResistance = (Parts[Id(r)].Tmp > 0) ? (float) Parts[Id(r)].Tmp : 4.0f;

                    if (Air.Pressure[ny / Cell * XCells + nx / Cell] >= -pressureResistance && Air.Pressure[ny / Cell * XCells + nx / Cell] <= pressureResistance)
                    {
                        //@ PHOT + INVIS -> NEUT + INVIS
                        PartChangeType(i, x, y, Pt.NEUT);
                        Parts[i].Ctype = 0;
                    }
                    break;
                }
                case Pt.BIZR:
                case Pt.BIZRG:
                case Pt.BIZRS:
                    //@ PHOT + BIZR/BIZRG/BIZRS -> ELEC + BIZR/BIZRG/BIZRS
                    PartChangeType(i, x, y, Pt.ELEC);
                    Parts[i].Ctype = 0;
                    break;
                case Pt.H2:
                    if ((Parts[i].Tmp & 0x1) == 0)
                    {
                        //@ PHOT + H2 -> PROT + ELEC
                        PartChangeType(i, x, y, Pt.PROT);
                        Parts[i].Ctype = 0;
                        Parts[i].Tmp2 = 0x1;

                        CreatePart(Id(r), x, y, Pt.ELEC);
                        return 1;
                    }
                    break;
                case Pt.GPMP:
                    if (Parts[Id(r)].Life == 0)
                    {
                        //@ PHOT + GPMP -> GRVT + GPMP
                        PartChangeType(i, x, y, Pt.GRVT);
                        Parts[i].Tmp = (int) (Parts[Id(r)].Temp - 273.15f);
                    }
                    break;
                }
                break;
            }
            case Pt.NEUT:
                //@ NEUT + GLAS/BGLA -> NEUT + GLAS/BGLA + PHOT
                if (Typ(r) == Pt.GLAS || Typ(r) == Pt.BGLA)
                    if (Random.Chance(1, 10))
                        CreateCherenkovPhoton(i);
                break;
            case Pt.ELEC:
                if (Typ(r) == Pt.GLOW)
                {
                    //@ ELEC + GLOW -> PHOT + GLOW
                    PartChangeType(i, x, y, Pt.PHOT);
                    Parts[i].Ctype = 0x3FFFFFFF;
                }
                break;
            case Pt.PROT:
                //@ PROT + INVIS -> NEUT + INVIS
                if (Typ(r) == Pt.INVIS)
                    PartChangeType(i, x, y, Pt.NEUT);
                break;
            case Pt.BIZR:
            case Pt.BIZRG:
                if (Typ(r) == Pt.FILT)
                    Parts[i].Ctype = Filt.InteractWavelengths(this, ref Parts[Id(r)], Parts[i].Ctype);
                break;
            }
            return 1;
        }
        //else e=1 , we are trying to swap the particles, return 0 no swap/move, 1 is still overlap/move, because the swap takes place later

        switch (Typ(r))
        {
        case Pt.VOID:
        case Pt.PVOD:
            // this is where void eats particles
            // void ctype already checked in eval_move
            KillPart(i);
            return 0;
        case Pt.BHOL:
        case Pt.NBHL:
            // this is where blackhole eats particles
            if (!Legacy)
            {
                Parts[Id(r)].Temp = Restrict(Parts[Id(r)].Temp + Parts[i].Temp / 2, MinTemp, MaxTemp);//3.0f;
            }
            KillPart(i);
            return 0;
        case Pt.WHOL:
        case Pt.NWHL:
            // whitehole eats anar
            if (Parts[i].Type == Pt.ANAR)
            {
                if (!Legacy)
                {
                    Parts[Id(r)].Temp = Restrict(Parts[Id(r)].Temp - (MaxTemp - Parts[i].Temp) / 2, MinTemp, MaxTemp);
                }
                KillPart(i);
                return 0;
            }
            break;
        case Pt.DEUT:
            if (Parts[i].Type == Pt.ELEC)
            {
                if (Parts[Id(r)].Life < 6000)
                    Parts[Id(r)].Life += 1;
                Parts[Id(r)].Temp = 0;
                KillPart(i);
                return 0;
            }
            break;
        case Pt.VIBR:
        case Pt.BVBR:
            if ((elements[Parts[i].Type].Properties & Props.Energy) != 0)
            {
                Parts[Id(r)].Tmp += 20;
                KillPart(i);
                return 0;
            }
            break;
        }

        switch (Parts[i].Type)
        {
        case Pt.NEUT:
            if ((elements[Typ(r)].Properties & Props.NeutronAbsorb) != 0)
            {
                KillPart(i);
                return 0;
            }
            break;
        case Pt.CNCT:
            {
                float cnctGravX, cnctGravY; // Calculate offset from gravity
                GetGravityField(x, y, elements[Pt.CNCT].Gravity, elements[Pt.CNCT].Gravity, out cnctGravX, out cnctGravY);
                int offsetX = 0, offsetY = 0;
                if (cnctGravX > 0.0f) offsetX++;
                else if (cnctGravX < 0.0f) offsetX--;
                if (cnctGravY > 0.0f) offsetY++;
                else if (cnctGravY < 0.0f) offsetY--;
                if ((offsetX != 0) != (offsetY != 0) && // Is this a different position (avoid diagonals, doesn't work well)
                    ((nx - x) * offsetX > 0 || (ny - y) * offsetY > 0) && // Is the destination particle below the moving particle
                    (Typ(Map[(y + offsetY) * XRes + x + offsetX]) == Pt.CNCT || Typ(Map[(y + offsetY) * XRes + x + offsetX]) == Pt.ROCK)) //check below CNCT for another CNCT or ROCK
                    return 0;
            }
            break;
        case Pt.GBMB:
            if (Parts[i].Life > 0)
                return 0;
            break;
        }

        if ((Walls[y / Cell * XCells + x / Cell] == PowderWall.ElectricHole && WallPower[y / Cell * XCells + x / Cell] == 0) && !(Walls[ny / Cell * XCells + nx / Cell] == PowderWall.ElectricHole && WallPower[ny / Cell * XCells + nx / Cell] == 0))
            return 0;

        int ri = Id(r); //ri is the particle number at r (pmap[ny][nx])
        if (r != 0)//the swap part, if we make it this far, swap
        {
            if (Parts[i].Type == Pt.NEUT) {
                // target material is NEUTPENETRATE, meaning it gets moved around when neutron passes
                int s = Map[y * XRes + x];
                if (s != 0 && (elements[Typ(s)].Properties & Props.NeutronPenetrate) == 0)
                    return 1; // if the element currently underneath neutron isn't NEUTPENETRATE, don't move anything except the neutron
                // if nothing is currently underneath neutron, only move target particle
                if (Walls[y / Cell * XCells + x / Cell] == PowderWall.AllowEnergy)
                    return 1; // do not drag target particle into an energy only wall
                if (s != 0)
                {
                    SetMap(nx, ny, (s & ~MapMask) | Parts[Id(s)].Type);
                    Parts[Id(s)].X = (float) nx;
                    Parts[Id(s)].Y = (float) ny;
                }
                else
                    SetMap(nx, ny, 0);
                Parts[ri].X = (float) x;
                Parts[ri].Y = (float) y;
                SetMap(x, y, MapEntry(ri, Parts[ri].Type));
                return 1;
            }

            if (Map[ny * XRes + nx] != 0 && Id(Map[ny * XRes + nx]) == ri)
                SetMap(nx, ny, 0);
            Parts[ri].X = Parts[i].X;
            Parts[ri].Y = Parts[i].Y;
            int rx = (int) (Parts[ri].X + 0.5f);
            int ry = (int) (Parts[ri].Y + 0.5f);
            SetMap(rx, ry, MapEntry(ri, Parts[ri].Type));
        }
        return 1;
    }

    public int DoMove(int i, int x, int y, float nxf, float nyf)
    {
        int nx = (int) (nxf + 0.5f), ny = (int) (nyf + 0.5f), result;
        if (EdgeMode == EdgeLoop)
        {
            bool x_ok = nx >= Cell && nx < XRes - Cell;
            bool y_ok = ny >= Cell && ny < YRes - Cell;
            if (!x_ok)
                nxf = Remainder(nxf - Cell + .5f, XRes - Cell * 2.0f) + Cell - .5f;
            if (!y_ok)
                nyf = Remainder(nyf - Cell + .5f, YRes - Cell * 2.0f) + Cell - .5f;
            nx = (int) (nxf + 0.5f);
            ny = (int) (nyf + 0.5f);

            /*if (!x_ok || !y_ok)
            {
                //make sure there isn't something blocking it on the other side
                //only needed if this if statement is moved after the try_move (like my mod)
                //if (!EvalMove(t, nx, ny, NULL) || (t == PT_PHOT && pmap[ny][nx]))
                // return -1;
            }*/
        }
        if (Parts[i].Type == Pt.NONE)
            return 0;
        result = TryMove(i, x, y, nx, ny);
        if (result != 0)
        {
            if (!Move(i, x, y, nxf, nyf))
                return -1;
        }
        return result;
    }

    private bool Move(int i, int x, int y, float nxf, float nyf)
    {
        var elements = Elements;
        int nx = (int) (nxf + 0.5f), ny = (int) (nyf + 0.5f);
        int t = Parts[i].Type;
        Parts[i].X = nxf;
        Parts[i].Y = nyf;
        if (ny != y || nx != x)
        {
            if (Map[y * XRes + x] != 0 && Id(Map[y * XRes + x]) == i)
                SetMap(x, y, 0);
            if (Photons[y * XRes + x] != 0 && Id(Photons[y * XRes + x]) == i)
                Photons[y * XRes + x] = 0;
            // kill_part if particle is out of bounds
            if (nx < Cell || nx >= XRes - Cell || ny < Cell || ny >= YRes - Cell)
            {
                KillPart(i);
                return false;
            }
            if ((elements[t].Properties & Props.Energy) != 0)
                Photons[ny * XRes + nx] = MapEntry(i, t);
            else if (t != 0)
                SetMap(nx, ny, MapEntry(i, t));
        }

        return true;
    }

    //kills particle number i
    public void KillPart(int i)
    {
        if (i < 0 || i >= MaxParticles)
            return;

        int x = (int) (Parts[i].X + 0.5f);
        int y = (int) (Parts[i].Y + 0.5f);

        var elements = Elements;
        int t = Parts[i].Type;
        if (t != 0 && elements[t].ChangeType != null)
        {
            elements[t].ChangeType!(this, i, x, y, t, Pt.NONE);
        }

        if (x >= 0 && y >= 0 && x < XRes && y < YRes)
        {
            if (Map[y * XRes + x] != 0 && Id(Map[y * XRes + x]) == i)
                SetMap(x, y, 0);
            else if (Photons[y * XRes + x] != 0 && Id(Photons[y * XRes + x]) == i)
                Photons[y * XRes + x] = 0;
        }

        // This shouldn't happen but ... you never know?
        if (t == Pt.NONE)
            return;

        ElementTotals[t]--;

        Free(i);
        ParticleCount -= 1;
    }

    public bool PartChangeType(int i, int x, int y, int t)
    {
        if (x < 0 || y < 0 || x >= XRes || y >= YRes || i >= MaxParticles || t < 0 || t >= ElementCount || Parts[i].Type == 0)
            return false;

        var elements = Elements;
        if (!elements[t].Enabled || t == Pt.NONE)
        {
            KillPart(i);
            return true;
        }
        if (elements[t].CreateAllowed != null)
        {
            if (!elements[t].CreateAllowed!(this, i, x, y, t))
                return false;
        }

        if (elements[Parts[i].Type].ChangeType != null)
            elements[Parts[i].Type].ChangeType!(this, i, x, y, Parts[i].Type, t);
        if (elements[t].ChangeType != null)
            elements[t].ChangeType!(this, i, x, y, Parts[i].Type, t);

        if (Parts[i].Type > 0 && Parts[i].Type < ElementCount && ElementTotals[Parts[i].Type] != 0)
            ElementTotals[Parts[i].Type]--;
        ElementTotals[t]++;

        Parts[i].Type = t;
        if ((elements[t].Properties & Props.Energy) != 0)
        {
            Photons[y * XRes + x] = MapEntry(i, t);
            if (Map[y * XRes + x] != 0 && Id(Map[y * XRes + x]) == i)
                SetMap(x, y, 0);
        }
        else
        {
            SetMap(x, y, MapEntry(i, t));
            if (Photons[y * XRes + x] != 0 && Id(Photons[y * XRes + x]) == i)
                Photons[y * XRes + x] = 0;
        }
        return false;
    }

    public int CreatePart(int p, int x, int y, int t, int v = -1)
    {
        int i, oldType = Pt.NONE;

        var elements = Elements;
        if (x < 0 || y < 0 || x >= XRes || y >= YRes || t <= 0 || t >= ElementCount || !elements[t].Enabled)
            return -1;

        if (t == Pt.SPRK && p != -3 && !(p == -2 && elements[Typ(Map[y * XRes + x])].CtypeDraw != null))
        {
            int type = Typ(Map[y * XRes + x]);
            int index = Id(Map[y * XRes + x]);
            if (type == Pt.WIRE)
            {
                Parts[index].Ctype = Pt.DUST;
                return index;
            }
            if (!(type == Pt.INST || (elements[type].Properties & Props.Conducts) != 0) || Parts[index].Life != 0)
                return -1;
            if (p == -2 && type == Pt.INST)
            {
                FloodINST(x, y);
                return index;
            }
            Parts[index].Type = Pt.SPRK;
            Parts[index].Life = 4;
            Parts[index].Ctype = type;
            SetMap(x, y, (Map[y * XRes + x] & ~MapMask) | Pt.SPRK);
            if (Parts[index].Temp + 10.0f < 673.0f && !Legacy && (type == Pt.METL || type == Pt.BMTL || type == Pt.BRMT || type == Pt.PSCN || type == Pt.NSCN || type == Pt.ETRD || type == Pt.NBLE || type == Pt.IRON))
                Parts[index].Temp = Parts[index].Temp + 10.0f;
            return index;
        }

        if (p == -2)
        {
            if (Map[y * XRes + x] != 0)
            {
                int drawOn = Typ(Map[y * XRes + x]);
                if (elements[drawOn].CtypeDraw != null)
                    elements[drawOn].CtypeDraw!(this, Id(Map[y * XRes + x]), t, v);
                return -1;
            }
            else if (IsWallBlocking(x, y, t))
                return -1;
            else if (Photons[y * XRes + x] != 0 && (elements[t].Properties & Props.Energy) != 0)
                return -1;
        }

        if (elements[t].CreateAllowed != null)
        {
            if (!elements[t].CreateAllowed!(this, p, x, y, t))
                return -1;
        }

        if (p == -1 || //creating from anything but brush
            p == -2 || //creating from brush
            p == -3) //skip pmap checks, e.g. for sing explosion
        {
            if (p == -1)
            {
                // If there is a particle, only allow creation if the new particle can occupy the same space as the existing particle
                // If there isn't a particle but there is a wall, check whether the new particle is allowed to be in it
                //   (not "!=2" for wall check because eval_move returns 1 for moving into empty space)
                // If there's no particle and no wall, assume creation is allowed
                if (Map[y * XRes + x] != 0 ? (EvalMove(t, x, y) != 2) : (Walls[y / Cell * XCells + x / Cell] != 0 && EvalMove(t, x, y) == 0))
                {
                    return -1;
                }
            }
            i = Alloc();
            if (i == -1)
            {
                return -1;
            }
            ParticleCount += 1;
        }
        else
        {
            int oldX = (int) (Parts[p].X + 0.5f);
            int oldY = (int) (Parts[p].Y + 0.5f);

            if (InBounds(oldX, oldY))
            {
                if (Map[oldY * XRes + oldX] != 0 && Id(Map[oldY * XRes + oldX]) == p)
                    SetMap(oldX, oldY, 0);
                if (Photons[oldY * XRes + oldX] != 0 && Id(Photons[oldY * XRes + oldX]) == p)
                    Photons[oldY * XRes + oldX] = 0;
            }

            oldType = Parts[p].Type;

            if (elements[oldType].ChangeType != null)
                elements[oldType].ChangeType!(this, p, oldX, oldY, oldType, t);
            if (oldType != 0)
                ElementTotals[oldType]--;

            i = p;
        }

        Parts[i] = elements[t].Default;
        Parts[i].Type = t;
        Parts[i].X = (float) x;
        Parts[i].Y = (float) y;

        //and finally set the pmap/photon maps to the newly created particle
        if ((elements[t].Properties & Props.Energy) != 0)
            Photons[y * XRes + x] = MapEntry(i, t);
        else
            SetMap(x, y, MapEntry(i, t));

        //Fancy dust effects for powder types
        if ((elements[t].Properties & Props.Powder) != 0 && PrettyPowder)
        {
            int sand = (int) ((p == -2 ? _brushSandColour : _sandColour) * 1.3);
            Rgb colour = elements[t].Colour;
            int colr = Clamp(colour.Red + sand + Random.Between(-20, 20) + Random.Between(-15, 15), 0, 255);
            int colg = Clamp(colour.Green + sand + Random.Between(-20, 20) + Random.Between(-15, 15), 0, 255);
            int colb = Clamp(colour.Blue + sand + Random.Between(-20, 20) + Random.Between(-15, 15), 0, 255);
            Parts[i].Dcolour = (uint) ((Random.Between(0, 149) << 24) | (colr << 16) | (colg << 8) | colb);
        }

        // Set non-static properties (such as randomly generated ones)
        if (elements[t].Create != null)
            elements[t].Create!(this, i, x, y, t, v);

        if (elements[t].ChangeType != null)
            elements[t].ChangeType!(this, i, x, y, oldType, t);

        ElementTotals[t]++;
        return i;
    }

    public int CreatePartTempVel(int i, int x, int y, int t)
    {
        var temp = Parts[i].Temp;
        var vx = Parts[i].Vx;
        var vy = Parts[i].Vy;

        var np = CreatePart(i, x, y, t);
        if (np >= 0)
        {
            Parts[np].Temp = temp;
            Parts[np].Vx = vx;
            Parts[np].Vy = vy;
        }

        return np;
    }

    //photons from PHOT going through GLOW
    private void CreateGainPhoton(int pp)
    {
        if (Full)
        {
            return;
        }
        var lr = 2 * Random.Between(0, 1) - 1; // -1 or 1
        var xx = Parts[pp].X - lr * 0.3f * Parts[pp].Vy;
        var yy = Parts[pp].Y + lr * 0.3f * Parts[pp].Vx;
        var nx = (int) (xx + 0.5f);
        var ny = (int) (yy + 0.5f);
        if (nx < 0 || ny < 0 || nx >= XRes || ny >= YRes)
        {
            return;
        }
        var g = Map[ny * XRes + nx];
        if (Typ(g) != Pt.GLOW)
        {
            return;
        }
        var oldTemp = Parts[Id(g)].Temp;
        var i = CreatePart(-3, nx, ny, Pt.PHOT);
        if (i == -1)
        {
            return;
        }
        Parts[i].X = xx;
        Parts[i].Y = yy;
        Parts[i].Vx = Parts[pp].Vx;
        Parts[i].Vy = Parts[pp].Vy;
        Parts[i].Temp = oldTemp;
        var temp_bin = (int) ((Parts[i].Temp - 273.0f) * 0.25f);
        if (temp_bin < 0) temp_bin = 0;
        if (temp_bin > 25) temp_bin = 25;
        Parts[i].Ctype = 0x1F << temp_bin;
    }

    //photons from NEUT going through GLAS
    private void CreateCherenkovPhoton(int pp)
    {
        if (Full)
        {
            return;
        }
        var nx = (int) (Parts[pp].X + 0.5f);
        var ny = (int) (Parts[pp].Y + 0.5f);
        var g = Map[ny * XRes + nx];
        if (Typ(g) != Pt.GLAS && Typ(g) != Pt.BGLA)
        {
            return;
        }
        if (Hypot(Parts[pp].Vx, Parts[pp].Vy) < 1.44f)
        {
            return;
        }
        var oldTemp = Parts[Id(g)].Temp;
        var i = CreatePart(-3, nx, ny, Pt.PHOT);
        if (i == -1)
        {
            return;
        }
        var lr = 2 * Random.Between(0, 1) - 1; // -1 or 1
        Parts[i].Ctype = 0x00000F80;
        Parts[i].X = Parts[pp].X;
        Parts[i].Y = Parts[pp].Y;
        Parts[i].Temp = oldTemp;
        Parts[i].Vx = Parts[pp].Vx - lr * 2.5f * Parts[pp].Vy;
        Parts[i].Vy = Parts[pp].Vy + lr * 2.5f * Parts[pp].Vx;
        /* photons have speed of light. no discussion. */
        var r = 1.269f / Hypot(Parts[i].Vx, Parts[i].Vy);
        Parts[i].Vx *= r;
        Parts[i].Vy *= r;
    }

    //calls kill_part with the particle located at x,y
    public void DeletePart(int x, int y)
    {
        int i;

        if (x < 0 || y < 0 || x >= XRes || y >= YRes)
            return;

        i = Photons[y * XRes + x] != 0 ? Photons[y * XRes + x] : Map[y * XRes + x];

        if (i == 0)
            return;
        KillPart(Id(i));
    }

    private bool TransitionPhase(int i)
    {
        var elements = Elements;

        var t = Parts[i].Type;
        var x = (int) (Parts[i].X + 0.5f);
        var y = (int) (Parts[i].Y + 0.5f);
        bool transitionOccurred = false;
        if (!Legacy)
        {
            float gel_scale = 1.0f;
            if (t == Pt.GEL)
                gel_scale = Parts[i].Tmp * 2.55f;

            if ((elements[t].Properties & Props.Liquid) != 0 && (t != Pt.GEL || gel_scale > (1 + Random.Between(0, 254))))
            {
                float convGravX, convGravY;
                GetGravityField(x, y, -2.0f, -2.0f, out convGravX, out convGravY);
                var offsetX = Clamp((int) Round(convGravX + x), x - 1, x + 1);
                var offsetY = Clamp((int) Round(convGravY + y), y - 1, y + 1);
                // Some heat convection for liquids
                if (offsetX != x || offsetY != y)
                {
                    var r = Map[offsetY * XRes + offsetX];
                    if (r != 0 && Parts[i].Type == Typ(r))
                    {
                        if (Parts[i].Temp > Parts[Id(r)].Temp)
                        {
                            var swappage = Parts[i].Temp;
                            Parts[i].Temp = Parts[Id(r)].Temp;
                            Parts[Id(r)].Temp = swappage;
                        }
                    }
                }
            }

            // Heat transfer code
            if (t != 0 && !IsHeatInsulator(Parts[i]) && Random.Chance((int) (elements[t].HeatConduct * gel_scale), 250))
            {
                // Heat transfer with air
                if (AmbientHeat && (elements[t].Properties & Props.NoAmbientHeat) == 0)
                {
                    var dtemp = Air.Heat[y / Cell * XCells + x / Cell] - Parts[i].Temp; // Temperature difference
                    var hc2 = HeatCapacityOf(Parts[i]);
                    var alpha = Min(0.04f, 0.4f * hc2); // alpha / heat_capacity must be < 1

                    // Here we completely ignore that there are CELL^2 "air pixels" in a cell, and the heat capacity of air
                    Parts[i].Temp = Restrict(Parts[i].Temp + alpha * dtemp / hc2, MinTemp, MaxTemp);
                    Air.Heat[y / Cell * XCells + x / Cell] = Restrict(Air.Heat[y / Cell * XCells + x / Cell] - alpha * dtemp, MinTemp, MaxTemp);
                }

                // Heat transfer with other elements
                var hc_total = 0.0f; // Total heat capacity of elements involved
                var c_heat = 0.0f; // Total heat distributed between elements
                var surround_hconduct = _heatShare; // IDs of elements which exchange heat

                for (var j = 0; j < 8; j++)
                {
                    surround_hconduct[j] = i;
                    var r = _around[j];

                    if (r == 0)
                        continue;

                    var rt = Typ(r);

                    // Check if we can conduct heat
                    if (rt == 0 || IsHeatInsulator(Parts[Id(r)])
                            || (t == Pt.FILT && (rt == Pt.BRAY || rt == Pt.BIZR || rt == Pt.BIZRG))
                            || (rt == Pt.FILT && (t == Pt.BRAY || t == Pt.PHOT || t == Pt.BIZR || t == Pt.BIZRG))
                            || (t == Pt.ELEC && rt == Pt.DEUT)
                            || (t == Pt.DEUT && rt == Pt.ELEC)
                            || (t == Pt.HSWC && rt == Pt.FILT && Parts[i].Tmp == 1)
                            || (t == Pt.FILT && rt == Pt.HSWC && Parts[Id(r)].Tmp == 1))
                        continue;

                    surround_hconduct[j] = Id(r);
                    var hc2 = HeatCapacityOf(Parts[Id(r)]);
                    c_heat += Parts[Id(r)].Temp * hc2;
                    hc_total += hc2;
                }

                // Add the current particle
                var hc = HeatCapacityOf(Parts[i]);
                c_heat += Parts[i].Temp * hc;
                hc_total += hc;

                // Equilibrium temperature
                float pt = Restrict(c_heat / hc_total, MinTemp, MaxTemp);

                Parts[i].Temp = pt;
                for (var j = 0; j < 8; j++)
                {
                    Parts[surround_hconduct[j]].Temp = pt;
                }

                var ctemph = pt;
                var ctempl = pt;
                // change boiling point with pressure
                if (((elements[t].Properties & Props.Liquid) != 0 && IsElementOrNone(elements[t].HighTemperatureTransition) && (elements[elements[t].HighTemperatureTransition].Properties & Props.Gas) != 0)
                        || t == Pt.LNTG || t == Pt.SLTW)
                    ctemph -= 2.0f * Air.Pressure[y / Cell * XCells + x / Cell];
                else if (((elements[t].Properties & Props.Gas) != 0 && IsElementOrNone(elements[t].LowTemperatureTransition) && (elements[elements[t].LowTemperatureTransition].Properties & Props.Liquid) != 0)
                        || t == Pt.WTRV)
                    ctempl -= 2.0f * Air.Pressure[y / Cell * XCells + x / Cell];
                var s = 1;

                //A fix for ice with ctype = 0
                if ((t == Pt.ICEI || t == Pt.SNOW) && (!IsElement(Parts[i].Ctype) || Parts[i].Ctype == Pt.ICEI || Parts[i].Ctype == Pt.SNOW))
                    Parts[i].Ctype = Pt.WATR;

                if (elements[t].HighTemperatureTransition != NoTransition && ctemph >= elements[t].HighTemperature)
                {
                    // particle type change due to high temperature
                    if (elements[t].HighTemperatureTransition != SpecialTransition)
                    {
                        if (t == Pt.FOG)
                            Parts[i].Ctype = 0; // clear unnecessary ctype
                        t = elements[t].HighTemperatureTransition;
                    }
                    else if (t == Pt.ICEI || t == Pt.SNOW)
                    {
                        if (Parts[i].Ctype > 0 && Parts[i].Ctype < ElementCount && Parts[i].Ctype != t)
                        {
                            if (elements[Parts[i].Ctype].LowTemperatureTransition == Pt.ICEI || elements[Parts[i].Ctype].LowTemperatureTransition == Pt.SNOW)
                            {
                                if (pt < elements[Parts[i].Ctype].LowTemperature)
                                    s = 0;
                            }
                            else if (pt < 273.15f)
                                s = 0;

                            if (s != 0)
                            {
                                t = Parts[i].Ctype;
                                Parts[i].Ctype = Pt.NONE;
                                Parts[i].Life = 0;
                            }
                        }
                        else
                            s = 0;
                    }
                    else if (t == Pt.SLTW)
                    {
                        //@ SLTW -> SALT/WTRV
                        t = Random.Chance(1, 4) ? Pt.SALT : Pt.WTRV;
                    }
                    else if (t == Pt.BRMT)
                    {
                        //@ BRMT(TUNG) -> LAVA(TUNG)
                        if (Parts[i].Ctype == Pt.TUNG)
                        {
                            if (ctemph < elements[Parts[i].Ctype].HighTemperature)
                                s = 0;
                            else
                            {
                                t = Pt.LAVA;
                                Parts[i].Type = Pt.TUNG;
                            }
                        }
                        else if (ctemph >= elements[t].HighTemperature)
                            t = Pt.LAVA;
                        else
                            s = 0;
                    }
                    else if (t == Pt.CRMC)
                    {
                        float pres = Max((Air.Pressure[y / Cell * XCells + x / Cell] + Air.Pressure[(y - 2) / Cell * XCells + x / Cell] + Air.Pressure[(y + 2) / Cell * XCells + x / Cell] + Air.Pressure[y / Cell * XCells + (x - 2) / Cell] + Air.Pressure[y / Cell * XCells + (x + 2) / Cell]) * 2.0f, 0.0f);
                        if (ctemph < pres + elements[Pt.CRMC].HighTemperature)
                            s = 0;
                        else
                            t = Pt.LAVA;
                    }
                    else if (t == Pt.RIME)
                    {
                        if (Parts[i].Tmp > 5)
                        {
                            //@ RIME -> ACID
                            t = Pt.ACID;
                            Parts[i].Life = 25 + 5 * Parts[i].Tmp;
                            Parts[i].Tmp = 0;
                        }
                        else
                        {
                            //@ RIME -> WATR
                            t = Parts[i].Ctype == Pt.DSTW ? Pt.DSTW : Pt.WATR;
                            Parts[i].Ctype = 0;
                        }
                    }
                    else
                        s = 0;
                }
                else if (elements[t].LowTemperatureTransition != NoTransition && ctempl < elements[t].LowTemperature)
                {
                    // particle type change due to low temperature
                    if (elements[t].LowTemperatureTransition != SpecialTransition)
                    {
                        t = elements[t].LowTemperatureTransition;
                    }
                    else if (t == Pt.WTRV)
                    {
                        //@ WTRV -> RIME/DSTW
                        t = (pt < 273.0f) ? Pt.RIME : Pt.DSTW;
                    }
                    else if (t == Pt.LAVA)
                    {
                        if (Parts[i].Ctype > 0 && Parts[i].Ctype < ElementCount && Parts[i].Ctype != Pt.LAVA && elements[Parts[i].Ctype].Enabled)
                        {
                            if (Parts[i].Ctype == Pt.THRM && pt >= elements[Pt.BMTL].HighTemperature)
                                s = 0;
                            else if ((Parts[i].Ctype == Pt.VIBR || Parts[i].Ctype == Pt.BVBR) && pt >= 273.15f)
                                s = 0;
                            else if (Parts[i].Ctype == Pt.TUNG)
                            {
                                // TUNG does its own melting in its update function, so HighTemperatureTransition is not LAVA so it won't be handled by the code for HighTemperatureTransition==PT_LAVA below
                                // However, the threshold is stored in HighTemperature to allow it to be changed from Lua
                                if (pt >= elements[Parts[i].Ctype].HighTemperature)
                                    s = 0;
                            }
                            else if (Parts[i].Ctype == Pt.CRMC)
                            {
                                float pres = Max((Air.Pressure[y / Cell * XCells + x / Cell] + Air.Pressure[(y - 2) / Cell * XCells + x / Cell] + Air.Pressure[(y + 2) / Cell * XCells + x / Cell] + Air.Pressure[y / Cell * XCells + (x - 2) / Cell] + Air.Pressure[y / Cell * XCells + (x + 2) / Cell]) * 2.0f, 0.0f);
                                if (ctemph >= pres + elements[Pt.CRMC].HighTemperature)
                                    s = 0;
                            }
                            else if (elements[Parts[i].Ctype].HighTemperatureTransition == Pt.LAVA || Parts[i].Ctype == Pt.HEAC)
                            {
                                if (pt >= elements[Parts[i].Ctype].HighTemperature)
                                    s = 0;
                            }
                            else if (pt >= 973.0f)
                                s = 0; // freezing point for lava with any other (not listed in ptransitions as turning into lava) ctype
                            if (s != 0)
                            {
                                t = Parts[i].Ctype;
                                Parts[i].Ctype = Pt.NONE;
                                if (t == Pt.THRM)
                                {
                                    //@ LAVA(THRM) -> BMTL
                                    Parts[i].Tmp = 0;
                                    t = Pt.BMTL;
                                }
                                if (t == Pt.PLUT)
                                {
                                    //@ LAVA(PLUT) -> LAVA
                                    Parts[i].Tmp = 0;
                                    t = Pt.LAVA;
                                }
                            }
                        }
                        else if (pt < 973.0f)
                            t = Pt.STNE; //@ LAVA -> STNE
                        else
                            s = 0;
                    }
                    else
                        s = 0;
                }
                else
                    s = 0;

                if (s != 0) // particle type change occurred
                {
                    if (t == Pt.ICEI || t == Pt.LAVA || t == Pt.SNOW)
                        Parts[i].Ctype = Parts[i].Type;
                    if (t == Pt.RIME)
                        Parts[i].Ctype = Pt.DSTW;
                    if (!(t == Pt.ICEI && Parts[i].Ctype == Pt.FRZW) && t != Pt.ACID)
                        Parts[i].Life = 0;
                    if (t == Pt.FIRE)
                    {
                        //hackish, if tmp isn't 0 the FIRE might turn into DSTW later
                        //idealy transitions should use CreatePart(i) but some elements rely on properties staying constant
                        //and I don't feel like checking each one right now
                        Parts[i].Tmp = 0;

                        if (Parts[i].Type == Pt.SEED)
                        {
                            Parts[i].Ctype = 0;
                            Parts[i].Tmp2 = 0;
                            Parts[i].Tmp3 = 0;
                            Parts[i].Tmp4 = 0;
                        }
                    }
                    if ((elements[t].Properties & Props.Gas) != 0 && (elements[Parts[i].Type].Properties & Props.Gas) == 0)
                        Air.Pressure[y / Cell * XCells + x / Cell] += 0.50f;

                    if (t == Pt.NONE)
                    {
                        KillPart(i);
                        return true;
                    }
                    // part_change_type could refuse to change the type and kill the particle
                    // for example, changing type to STKM but one already exists
                    // we need to account for that to not cause simulation corruption issues
                    if (PartChangeType(i, x, y, t))
                        return true;

                    if (t == Pt.FIRE || t == Pt.PLSM || t == Pt.CFLM)
                        Parts[i].Life = Random.Between(120, 169);
                    if (t == Pt.LAVA)
                    {
                        if (Parts[i].Ctype == Pt.BRMT) Parts[i].Ctype = Pt.BMTL;
                        else if (Parts[i].Ctype == Pt.SAND) Parts[i].Ctype = Pt.GLAS;
                        else if (Parts[i].Ctype == Pt.BGLA) Parts[i].Ctype = Pt.GLAS;
                        else if (Parts[i].Ctype == Pt.PQRT) Parts[i].Ctype = Pt.QRTZ;
                        else if (Parts[i].Ctype == Pt.LITH && Parts[i].Tmp2 > 3) Parts[i].Ctype = Pt.GLAS;
                        Parts[i].Life = Random.Between(240, 359);
                    }
                    transitionOccurred = true;
                }

                pt = Parts[i].Temp = Restrict(Parts[i].Temp, MinTemp, MaxTemp);
                if (t == Pt.LAVA)
                {
                    Parts[i].Life = (int) Restrict((Parts[i].Temp - 700) / 7, 0, 400);
                    if (Parts[i].Ctype == Pt.THRM && Parts[i].Tmp > 0)
                    {
                        Parts[i].Tmp--;
                        Parts[i].Temp = 3500;
                    }
                    if (Parts[i].Ctype == Pt.PLUT && Parts[i].Tmp > 0)
                    {
                        Parts[i].Tmp--;
                        Parts[i].Temp = MaxTemp;
                    }
                }
            }
            else
            {
                if ((Air.BlockHeat[y / Cell * XCells + x / Cell] & 0x8) == 0)
                    Air.BlockHeat[y / Cell * XCells + x / Cell]++;
                Parts[i].Temp = Restrict(Parts[i].Temp, MinTemp, MaxTemp);
            }
        }

        if (t == Pt.LIFE)
        {
            Parts[i].Temp = Restrict(Parts[i].Temp - 50.0f, MinTemp, MaxTemp);
        }
        //spark updates from walls
        if ((elements[t].Properties & Props.Conducts) != 0 || t == Pt.SPRK)
        {
            var nx = x % Cell;
            if (nx == 0)
                nx = x / Cell - 1;
            else if (nx == Cell - 1)
                nx = x / Cell + 1;
            else
                nx = x / Cell;
            var ny = y % Cell;
            if (ny == 0)
                ny = y / Cell - 1;
            else if (ny == Cell - 1)
                ny = y / Cell + 1;
            else
                ny = y / Cell;
            if (nx >= 0 && ny >= 0 && nx < XCells && ny < YCells)
            {
                if (t != Pt.SPRK)
                {
                    if (WallPower[ny * XCells + nx] == 12 && Parts[i].Life == 0 && Walls[ny * XCells + nx] != PowderWall.Stasis)
                    {
                        PartChangeType(i, x, y, Pt.SPRK);
                        Parts[i].Life = 4;
                        Parts[i].Ctype = t;
                        t = Pt.SPRK;
                    }
                }
                else if (Walls[ny * XCells + nx] == PowderWall.Detect || Walls[ny * XCells + nx] == PowderWall.Electric || Walls[ny * XCells + nx] == PowderWall.AllowLiquid || Walls[ny * XCells + nx] == PowderWall.Conductive || Walls[ny * XCells + nx] == PowderWall.AllowAllElectric || Walls[ny * XCells + nx] == PowderWall.ElectricHole)
                    SetEmap(nx, ny);
            }
        }

        //the basic explosion, from the .explosive variable
        if ((elements[t].Explosive & 2) != 0 && Air.Pressure[y / Cell * XCells + x / Cell] > 2.5f)
        {
            Parts[i].Life = Random.Between(180, 259);
            Parts[i].Temp = Restrict(elements[Pt.FIRE].Default.Temp + (elements[t].Flammable / 2), MinTemp, MaxTemp);
            t = Pt.FIRE;
            PartChangeType(i, x, y, t);
            Air.Pressure[y / Cell * XCells + x / Cell] += 0.25f * Cfds;
        }

        {
            var s = 1;
            var gravtot = Abs(GravityX[y / Cell * XCells + x / Cell]) +
                        Abs(GravityY[y / Cell * XCells + x / Cell]);
            if (elements[t].HighPressureTransition != NoTransition && Air.Pressure[y / Cell * XCells + x / Cell] > elements[t].HighPressure) {
                // particle type change due to high pressure
                if (elements[t].HighPressureTransition != SpecialTransition)
                    t = elements[t].HighPressureTransition;
                else if (t == Pt.BMTL) {
                    if (Air.Pressure[y / Cell * XCells + x / Cell] > 2.5f)
                        t = Pt.BRMT;
                    else if (Air.Pressure[y / Cell * XCells + x / Cell] > 1.0f && Parts[i].Tmp == 1)
                        t = Pt.BRMT;
                    else s = 0;
                }
                else s = 0;
            } else if (elements[t].LowPressureTransition != NoTransition && Air.Pressure[y / Cell * XCells + x / Cell] < elements[t].LowPressure && gravtot <= (elements[t].LowPressure / 4.0f)) {
                // particle type change due to low pressure
                if (elements[t].LowPressureTransition != SpecialTransition)
                    t = elements[t].LowPressureTransition;
                else s = 0;
            } else if (elements[t].HighPressureTransition != NoTransition && gravtot > (elements[t].HighPressure / 4.0f)) {
                // particle type change due to high gravity
                if (elements[t].HighPressureTransition != SpecialTransition)
                    t = elements[t].HighPressureTransition;
                else if (t == Pt.BMTL) {
                    if (gravtot > 0.625f)
                        t = Pt.BRMT;
                    else if (gravtot > 0.25f && Parts[i].Tmp == 1)
                        t = Pt.BRMT;
                    else s = 0;
                }
                else s = 0;
            } else s = 0;

            // particle type change occurred
            if (s != 0)
            {
                if (t == Pt.NONE)
                {
                    KillPart(i);
                    return true;
                }
                Parts[i].Life = 0;

                // To prevent PIPE -> BRMT setting BRMT's ctype
                if (t == Pt.BRMT)
                {
                    Parts[i].Ctype = 0;
                    Parts[i].Tmp = 0;
                    Parts[i].Tmp2 = 0;
                    Parts[i].Tmp3 = 0;
                    Parts[i].Tmp4 = 0;
                }

                // part_change_type could refuse to change the type and kill the particle
                // for example, changing type to STKM but one already exists
                // we need to account for that to not cause simulation corruption issues
                if (PartChangeType(i, x, y, t))
                    return true;
                if (t == Pt.FIRE)
                    Parts[i].Life = Random.Between(120, 169);
                transitionOccurred = true;
            }
        }
        return transitionOccurred;
    }

    private void MovementPhase(int i, int surroundSpace, int nt, float gravityX, float gravityY)
    {
        var elements = Elements;

        var t = Parts[i].Type;
        var x = (int) (Parts[i].X + 0.5f);
        var y = (int) (Parts[i].Y + 0.5f);
        int fin_x, fin_y, clear_x, clear_y;
        float fin_xf, fin_yf, clear_xf, clear_yf;
        PlanMove(i, x, y, out fin_x, out fin_y, out fin_xf, out fin_yf, out clear_x, out clear_y, out clear_xf, out clear_yf);

        var stagnant = Parts[i].Flags & FlagStagnant;
        Parts[i].Flags &= ~FlagStagnant;

        if (t == Pt.STKM || t == Pt.STKM2 || t == Pt.FIGH)
        {
            //head movement, let head pass through anything
            Parts[i].X += Parts[i].Vx;
            Parts[i].Y += Parts[i].Vy;
            int nx = (int) ((float) Parts[i].X + 0.5f);
            int ny = (int) ((float) Parts[i].Y + 0.5f);
            if (EdgeMode == EdgeLoop)
            {
                bool x_ok = nx >= Cell && nx < XRes - Cell;
                bool y_ok = ny >= Cell && ny < YRes - Cell;
                int oldnx = nx, oldny = ny;
                if (!x_ok)
                {
                    Parts[i].X = Remainder(Parts[i].X - Cell + .5f, XRes - Cell * 2.0f) + Cell - .5f;
                    nx = (int) ((float) Parts[i].X + 0.5f);
                }
                if (!y_ok)
                {
                    Parts[i].Y = Remainder(Parts[i].Y - Cell + .5f, YRes - Cell * 2.0f) + Cell - .5f;
                    ny = (int) ((float) Parts[i].Y + 0.5f);
                }

                if (!x_ok || !y_ok) //when moving from left to right stickmen might be able to fall through solid things, fix with "EvalMove(t, nx+diffx, ny+diffy, NULL)" but then they die instead
                {
                    //adjust stickmen legs
                    Stickman? stickman = null;
                    int t2 = Parts[i].Type;
                    if (t2 == Pt.STKM)
                        stickman = Player;
                    else if (t2 == Pt.STKM2)
                        stickman = Player2;
                    else if (t2 == Pt.FIGH && Parts[i].Tmp >= 0 && Parts[i].Tmp < MaxFighters)
                        stickman = Fighters[Parts[i].Tmp];

                    if (stickman != null)
                    {
                        var diff = new Vec2f(nx - oldnx, ny - oldny);
                        for (int i2 = 0; i2 < 4; i2++)
                        {
                            stickman.Legs[i2] += diff;
                            stickman.Legsp[i2] += diff;
                            stickman.Accs[i2] = stickman.Accs[i2] * 0.95f;
                        }
                    }
                    Parts[i].Vy *= .95f;
                    Parts[i].Vx *= .95f;
                }
            }
            if (ny != y || nx != x)
            {
                if (Map[y * XRes + x] != 0 && Id(Map[y * XRes + x]) == i)
                    SetMap(x, y, 0);
                else if (Photons[y * XRes + x] != 0 && Id(Photons[y * XRes + x]) == i)
                    Photons[y * XRes + x] = 0;
                if (nx < Cell || nx >= XRes - Cell || ny < Cell || ny >= YRes - Cell)
                {
                    KillPart(i);
                    return;
                }
                if ((elements[t].Properties & Props.Energy) != 0)
                    Photons[ny * XRes + nx] = MapEntry(i, t);
                else if (t != 0)
                    SetMap(nx, ny, MapEntry(i, t));
            }
        }
        else if ((elements[t].Properties & Props.Energy) != 0)
        {
            if (t == Pt.PHOT)
            {
                if ((Parts[i].Flags & FlagSkipmove) != 0)
                {
                    Parts[i].Flags &= ~FlagSkipmove;
                    return;
                }

                if (EvalMove(Pt.PHOT, fin_x, fin_y) != 0)
                {
                    int rt = Typ(Map[fin_y * XRes + fin_x]);
                    int lt = Typ(Map[y * XRes + x]);
                    int rt_glas = (rt == Pt.GLAS || rt == Pt.BGLA) ? 1 : 0;
                    int lt_glas = (lt == Pt.GLAS || lt == Pt.BGLA) ? 1 : 0;
                    if ((rt_glas != 0 && lt_glas == 0) || (lt_glas != 0 && rt_glas == 0))
                    {
                        if (!TryGetNormal(Refract | (uint) t, Parts[i].X, Parts[i].Y, Parts[i].Vx, Parts[i].Vy, out var nrx, out var nry)) {
                            KillPart(i);
                            return;
                        }
                        var r = GetWavelengthBin(ref Parts[i].Ctype);
                        if (r == -1 || (Parts[i].Ctype & 0x3FFFFFFF) == 0)
                        {
                            KillPart(i);
                            return;
                        }
                        var nn = GlassIor - GlassDisp * (r - 30) / 30.0f;
                        nn *= nn;

                        var enter = rt_glas != 0 && lt_glas == 0;
                        nrx = enter ? -nrx : nrx;
                        nry = enter ? -nry : nry;
                        nn = enter ? 1.0f / nn : nn;
                        var ct1 = Parts[i].Vx * nrx + Parts[i].Vy * nry;
                        var ct2 = 1.0f - (nn * nn) * (1.0f - (ct1 * ct1));
                        if (ct2 < 0.0f) {
                            // total internal reflection
                            Parts[i].Vx -= 2.0f * ct1 * nrx;
                            Parts[i].Vy -= 2.0f * ct1 * nry;
                            fin_xf = Parts[i].X;
                            fin_yf = Parts[i].Y;
                            fin_x = x;
                            fin_y = y;
                        } else {
                            // refraction
                            ct2 = Sqrt(ct2);
                            ct2 = ct2 - nn * ct1;
                            Parts[i].Vx = nn * Parts[i].Vx + ct2 * nrx;
                            Parts[i].Vy = nn * Parts[i].Vy + ct2 * nry;
                        }
                    }
                }
            }
            if (stagnant != 0)//FLAG_STAGNANT set, was reflected on previous frame
            {
                // cast coords as int then back to float for compatibility with existing saves
                if (DoMove(i, x, y, (float) fin_x, (float) fin_y) == 0 && Parts[i].Type != 0) {
                    KillPart(i);
                    return;
                }
            }
            else if (DoMove(i, x, y, fin_xf, fin_yf) == 0)
            {
                if (Parts[i].Type == Pt.NONE)
                    return;
                // reflection
                Parts[i].Flags |= FlagStagnant;
                if (t == Pt.NEUT && Random.Chance(1, 10))
                {
                    KillPart(i);
                    return;
                }
                var r = Map[fin_y * XRes + fin_x];

                if ((Typ(r) == Pt.PIPE || Typ(r) == Pt.PPIP) && Typ(Parts[Id(r)].Ctype) == 0)
                {
                    Pipe.TransferPartToPipe(this, ref Parts[i], ref Parts[Id(r)]);
                    return;
                }

                if (t == Pt.PHOT)
                {
                    var mask = elements[Typ(r)].PhotonReflectWavelengths;
                    if (Typ(r) == Pt.LITH)
                    {
                        int wl_bin = Parts[Id(r)].Ctype / 4;
                        if (wl_bin < 0) wl_bin = 0;
                        if (wl_bin > 25) wl_bin = 25;
                        mask = (uint) (0x1F << wl_bin);
                    }
                    else if (Typ(r) == Pt.SEED)
                    {
                        // Reflect different wavelengths based on SEED's color genes
                        int colour = (Parts[Id(r)].Ctype >> PlntColour) & 0x3f;

                        mask |= (uint) (((colour & 0b110000) != 0) ? 0 : (1 << 25)); // Red
                        mask |= (uint) (((colour & 0b001100) != 0) ? 0 : (1 << 15)); // Green
                        mask |= (uint) (((colour & 0b000011) != 0) ? 0 : (1 << 5)); // Blue
                    }
                    Parts[i].Ctype &= (int) mask;
                }

                if (TryGetNormal((uint) t, Parts[i].X, Parts[i].Y, Parts[i].Vx, Parts[i].Vy, out var nrx, out var nry))
                {
                    if (Typ(r) == Pt.CRMC)
                    {
                        float r2 = Random.Between(-50, 50) * 0.01f, rx, ry, anrx, anry;
                        r2 = r2 * r2 * r2;
                        rx = Cos(r2); ry = Sin(r2);
                        anrx = rx * nrx + ry * nry;
                        anry = rx * nry - ry * nrx;
                        var dp = anrx * Parts[i].Vx + anry * Parts[i].Vy;
                        Parts[i].Vx -= 2.0f * dp * anrx;
                        Parts[i].Vy -= 2.0f * dp * anry;
                    }
                    else
                    {
                        var dp = nrx * Parts[i].Vx + nry * Parts[i].Vy;
                        Parts[i].Vx -= 2.0f * dp * nrx;
                        Parts[i].Vy -= 2.0f * dp * nry;
                    }
                    // leave the actual movement until next frame so that reflection of fast particles and refraction happen correctly
                }
                else
                {
                    if (t != Pt.NEUT)
                        KillPart(i);
                    return;
                }
                if ((Parts[i].Ctype & 0x3FFFFFFF) == 0 && t == Pt.PHOT)
                {
                    KillPart(i);
                    return;
                }
            }
        }
        else if (elements[t].Falldown == 0)
        {
            // gasses and solids (but not powders)
            if (DoMove(i, x, y, fin_xf, fin_yf) == 0)
            {
                if (Parts[i].Type == Pt.NONE)
                    return;
                // can't move there, so bounce off
                if (fin_x > x + MoveStep) fin_x = x + MoveStep;
                if (fin_x < x - MoveStep) fin_x = x - MoveStep;
                if (fin_y > y + MoveStep) fin_y = y + MoveStep;
                if (fin_y < y - MoveStep) fin_y = y - MoveStep;
                if (DoMove(i, x, y, (float) (2 * x - fin_x), (float) fin_y) != 0)
                {
                    Parts[i].Vx *= elements[t].Collision;
                }
                else if (DoMove(i, x, y, (float) fin_x, (float) (2 * y - fin_y)) != 0)
                {
                    Parts[i].Vy *= elements[t].Collision;
                }
                else
                {
                    Parts[i].Vx *= elements[t].Collision;
                    Parts[i].Vy *= elements[t].Collision;
                }
            }
        }
        else
        {
            // Checking stagnant is cool, but then it doesn't update when you change it later.
            if (WaterEqualTest && elements[t].Falldown == 2 && Random.Chance(1, 200))
            {
                if (FloodWater(x, y, i))
                    return;
            }
            // liquids and powders
            if (DoMove(i, x, y, fin_xf, fin_yf) == 0)
            {
                if (Parts[i].Type == Pt.NONE)
                    return;
                if (fin_x != x && DoMove(i, x, y, fin_xf, clear_yf) != 0)
                {
                    Parts[i].Vx *= elements[t].Collision;
                    Parts[i].Vy *= elements[t].Collision;
                }
                else if (fin_y != y && DoMove(i, x, y, clear_xf, fin_yf) != 0)
                {
                    Parts[i].Vx *= elements[t].Collision;
                    Parts[i].Vy *= elements[t].Collision;
                }
                else
                {
                    var pGravX = gravityX;
                    var pGravY = gravityY;
                    var r = Random.Between(0, 1) * 2 - 1;// position search direction (left/right first)
                    if ((clear_x != x || clear_y != y || nt != 0 || surroundSpace != 0) &&
                        (Abs(Parts[i].Vx) > 0.01f || Abs(Parts[i].Vy) > 0.01f))
                    {
                        // allow diagonal movement if target position is blocked
                        // but no point trying this if particle is stuck in a block of identical particles
                        var dx = Parts[i].Vx - Parts[i].Vy * r;
                        var dy = Parts[i].Vy + Parts[i].Vx * r;

                        var mv = Max(Abs(dx), Abs(dy));
                        dx /= mv;
                        dy /= mv;
                        if (DoMove(i, x, y, clear_xf + dx, clear_yf + dy) != 0)
                        {
                            Parts[i].Vx *= elements[t].Collision;
                            Parts[i].Vy *= elements[t].Collision;
                            return;
                        }
                        {
                            var swappage = dx;
                            dx = dy * r;
                            dy = -swappage * r;
                        }
                        if (DoMove(i, x, y, clear_xf + dx, clear_yf + dy) != 0)
                        {
                            Parts[i].Vx *= elements[t].Collision;
                            Parts[i].Vy *= elements[t].Collision;
                            return;
                        }
                    }
                    if (elements[t].Falldown > 1 && Gravity == null && GravityMode == GravVertical && Parts[i].Vy > Abs(Parts[i].Vx))
                    {
                        var s = 0;
                        // stagnant is true if FLAG_STAGNANT was set for this particle in previous frame
                        int rt;
                        if (stagnant == 0 || nt != 0) //nt is if there is an something else besides the current particle type, around the particle
                            rt = 30;//slight less water lag, although it changes how it moves a lot
                        else
                            rt = 10;

                        if (t == Pt.GEL)
                            rt = (int) (Parts[i].Tmp * 0.20f + 5.0f);

                        int nx = -1, ny = -1;
                        var end = r > 0 ? Min(clear_x + rt, XRes) : Max(clear_x - rt, 0) - 1;
                        for (var j = clear_x + r; j >= 0 && j >= clear_x - rt && j < clear_x + rt && j < XRes; j += r)
                        {
                            // Nothing happens where both rows hold only this element.
                            var stop = SkipRun(clear_y, t, j, r, end);
                            if (fin_y != clear_y && stop != j)
                                stop = SkipRun(fin_y, t, j, r, stop);
                            j = stop;
                            if (j == end)
                                break;

                            if ((Typ(Map[fin_y * XRes + j]) != t || Walls[fin_y / Cell * XCells + j / Cell] != 0)
                                && (s = DoMove(i, x, y, (float) j, fin_yf)) != 0)
                            {
                                nx = (int) (Parts[i].X + 0.5f);
                                ny = (int) (Parts[i].Y + 0.5f);
                                break;
                            }
                            if (fin_y != clear_y && (Typ(Map[clear_y * XRes + j]) != t || Walls[clear_y / Cell * XCells + j / Cell] != 0)
                                && (s = DoMove(i, x, y, (float) j, clear_yf)) != 0)
                            {
                                nx = (int) (Parts[i].X + 0.5f);
                                ny = (int) (Parts[i].Y + 0.5f);
                                break;
                            }
                            if (Typ(Map[clear_y * XRes + j]) != t || (Walls[clear_y / Cell * XCells + j / Cell] != 0 && Walls[clear_y / Cell * XCells + j / Cell] != PowderWall.Stream))
                                break;
                        }

                        r = (Parts[i].Vy > 0) ? 1 : -1;

                        if (s == 1)
                            for (var j = ny + r; j >= 0 && j < YRes && j >= ny - rt && j < ny + rt; j += r)
                            {
                                if ((Typ(Map[j * XRes + nx]) != t || Walls[j / Cell * XCells + nx / Cell] != 0) && DoMove(i, nx, ny, (float) nx, (float) j) != 0)
                                    break;
                                if (Typ(Map[j * XRes + nx]) != t || (Walls[j / Cell * XCells + nx / Cell] != 0 && Walls[j / Cell * XCells + nx / Cell] != PowderWall.Stream))
                                    break;
                            }
                        else if (s == -1) {} // particle is out of bounds
                        else if ((clear_x != x || clear_y != y) && DoMove(i, x, y, clear_xf, clear_yf) != 0) {}
                        else Parts[i].Flags |= FlagStagnant;
                        Parts[i].Vx *= elements[t].Collision;
                        Parts[i].Vy *= elements[t].Collision;
                    }
                    else if (elements[t].Falldown > 1 && Abs(pGravX * Parts[i].Vx + pGravY * Parts[i].Vy) > Abs(pGravY * Parts[i].Vx - pGravX * Parts[i].Vy))
                    {
                        float nxf, nyf, prev_pGravX = 0, prev_pGravY = 0, ptGrav = elements[t].Gravity;
                        var s = 0;
                        // stagnant is true if FLAG_STAGNANT was set for this particle in previous frame
                        // nt is if there is something else besides the current particle type around the particle
                        // 30 gives slightly less water lag, although it changes how it moves a lot
                        var rt = (stagnant == 0 || nt != 0) ? 30 : 10;

                        // clear_xf, clear_yf is the last known position that the particle should almost certainly be able to move to
                        nxf = clear_xf;
                        nyf = clear_yf;
                        var nx = clear_x;
                        var ny = clear_y;
                        var pullCell = -1;
                        // Look for spaces to move horizontally (perpendicular to gravity direction), keep going until a space is found or the number of positions examined = rt
                        for (var j = 0; j < rt; j++)
                        {
                            // The pull is the same all over a cell, unless it is towards the middle.
                            var cell = (ny >> CellShift) * XCells + (nx >> CellShift);
                            if (cell != pullCell)
                            {
                                // Calculate overall gravity direction
                                GetGravityField(nx, ny, ptGrav, 1.0f, out pGravX, out pGravY);
                                // Scale gravity vector so that the largest component is 1 pixel
                                var mv = Max(Abs(pGravX), Abs(pGravY));
                                if (mv < 0.0001f) break;
                                pGravX /= mv;
                                pGravY /= mv;
                                if (GravityMode != GravRadial)
                                    pullCell = cell;
                            }
                            // Move 1 pixel perpendicularly to gravity
                            // r is +1/-1, to try moving left or right at random
                            if (j != 0)
                            {
                                // Not quite the gravity direction
                                // Gravity direction + last change in gravity direction
                                // This makes liquid movement a bit less frothy, particularly for balls of liquid in radial gravity. With radial gravity, instead of just moving along a tangent, the attempted movement will follow the curvature a bit better.
                                nxf += r * (pGravY * 2.0f - prev_pGravY);
                                nyf += -r * (pGravX * 2.0f - prev_pGravX);
                            }
                            else
                            {
                                nxf += r * pGravY;
                                nyf += -r * pGravX;
                            }
                            prev_pGravX = pGravX;
                            prev_pGravY = pGravY;
                            // Check whether movement is allowed
                            nx = (int) (nxf + 0.5f);
                            ny = (int) (nyf + 0.5f);
                            if (nx < 0 || ny < 0 || nx >= XRes || ny >= YRes)
                                break;
                            if (Typ(Map[ny * XRes + nx]) != t || Walls[ny / Cell * XCells + nx / Cell] != 0)
                            {
                                s = DoMove(i, x, y, nxf, nyf);
                                if (s != 0)
                                {
                                    // Movement was successful
                                    nx = (int) (Parts[i].X + 0.5f);
                                    ny = (int) (Parts[i].Y + 0.5f);
                                    break;
                                }
                                // A particle of a different type, or a wall, was found. Stop trying to move any further horizontally unless the wall should be completely invisible to particles.
                                if (Typ(Map[ny * XRes + nx]) != t || Walls[ny / Cell * XCells + nx / Cell] != PowderWall.Stream)
                                    break;
                            }
                        }
                        if (s == 1)
                        {
                            // The particle managed to move horizontally, now try to move vertically (parallel to gravity direction)
                            // Keep going until the particle is blocked (by something that isn't the same element) or the number of positions examined = rt
                            clear_x = nx;
                            clear_y = ny;
                            for (var j = 0; j < rt; j++)
                            {
                                // Calculate overall gravity direction
                                GetGravityField(nx, ny, ptGrav, 1.0f, out pGravX, out pGravY);
                                // Scale gravity vector so that the largest component is 1 pixel
                                var mv = Max(Abs(pGravX), Abs(pGravY));
                                if (mv < 0.0001f) break;
                                pGravX /= mv;
                                pGravY /= mv;
                                // Move 1 pixel in the direction of gravity
                                nxf += pGravX;
                                nyf += pGravY;
                                nx = (int) (nxf + 0.5f);
                                ny = (int) (nyf + 0.5f);
                                if (nx < 0 || ny < 0 || nx >= XRes || ny >= YRes)
                                    break;
                                // If the space is anything except the same element (a wall, empty space, or occupied by a particle of a different element), try to move into it
                                if (Typ(Map[ny * XRes + nx]) != t || Walls[ny / Cell * XCells + nx / Cell] != 0)
                                {
                                    s = DoMove(i, clear_x, clear_y, nxf, nyf);
                                    if (s != 0 || Typ(Map[ny * XRes + nx]) != t || Walls[ny / Cell * XCells + nx / Cell] != PowderWall.Stream)
                                        break; // found the edge of the liquid and movement into it succeeded, so stop moving down
                                }
                            }
                        }
                        else if (s == -1) {} // particle is out of bounds
                        else if ((clear_x != x || clear_y != y) && DoMove(i, x, y, clear_xf, clear_yf) != 0) {} // try moving to the last clear position
                        else Parts[i].Flags |= FlagStagnant;
                        Parts[i].Vx *= elements[t].Collision;
                        Parts[i].Vy *= elements[t].Collision;
                    }
                    else
                    {
                        // if interpolation was done, try moving to last clear position
                        if ((clear_x != x || clear_y != y) && DoMove(i, x, y, clear_xf, clear_yf) != 0) {}
                        else Parts[i].Flags |= FlagStagnant;
                        Parts[i].Vx *= elements[t].Collision;
                        Parts[i].Vy *= elements[t].Collision;
                    }
                }
            }
        }
    }

    private void SimulateGoL()
    {
        _golTimer = 0;
        if (_golNeighbours.Length == 0)
        {
            _golNeighbours = new uint[MaxParticles];
            _golOthers = new uint[MaxParticles * 4];
        }

        var map = Map;
        var first = _golNeighbours;
        var others = _golOthers;
        _golDying.Clear();
        for (int i = 0; i < Active; ++i)
        {
            ref var part = ref Parts[i];
            if (part.Type != Pt.LIFE)
            {
                continue;
            }
            var x = (int) (part.X + 0.5f);
            var y = (int) (part.Y + 0.5f);
            if (x < Cell || y < Cell || x >= XRes - Cell || y >= YRes - Cell)
            {
                continue;
            }
            uint golnum = (uint) part.Ctype;
            uint ruleset = golnum;
            if (golnum < GolCount)
            {
                ruleset = (uint) GolRules[golnum].Rule;
                golnum += 1;
            }
            if (part.Tmp2 == (int) ((ruleset >> 17) & 0xF) + 1)
            {
                // Only cells at the very edge have neighbours on the other side.
                if (x > Cell && y > Cell && x < XRes - Cell - 1 && y < YRes - Cell - 1)
                {
                    var at = y * XRes + x;
                    AddLife(map, first, at - XRes - 1, golnum | 0xFU << 24);
                    AddLife(map, first, at - XRes, golnum | 0xCU << 24);
                    AddLife(map, first, at - XRes + 1, golnum | 0xDU << 24);
                    AddLife(map, first, at - 1, golnum | 0x3U << 24);
                    AddLife(map, first, at + 1, golnum | 0x1U << 24);
                    AddLife(map, first, at + XRes - 1, golnum | 0x7U << 24);
                    AddLife(map, first, at + XRes, golnum | 0x4U << 24);
                    AddLife(map, first, at + XRes + 1, golnum | 0x5U << 24);
                    continue;
                }

                for (int yy = -1; yy <= 1; ++yy)
                {
                    for (int xx = -1; xx <= 1; ++xx)
                    {
                        if (xx == 0 && yy == 0)
                            continue;

                        int ax = ((x + xx + XRes - 3 * Cell) % (XRes - 2 * Cell)) + Cell;
                        int ay = ((y + yy + YRes - 3 * Cell) % (YRes - 2 * Cell)) + Cell;
                        AddLife(map, first, ay * XRes + ax, (uint) ((yy & 3) << 26 | (xx & 3) << 24) | golnum);
                    }
                }
            }
            else
            {
                if (!(Walls[y / Cell * XCells + x / Cell] == PowderWall.Stasis && WallPower[y / Cell * XCells + x / Cell] < 8))
                {
                    part.Tmp2 -= 1;
                }
            }
        }
        for (int y = Cell; y < YRes - Cell; ++y)
        {
            for (int x = Cell; x < XRes - Cell; ++x)
            {
                int r = Map[y * XRes + x];
                if (r != 0 && Typ(r) != Pt.LIFE)
                {
                    continue;
                }
                var nl0 = first[y * XRes + x];
                if (r != 0 || nl0 != 0)
                {
                    // * Get overall neighbour count (bits 30..28).
                    uint neighbours = nl0 != 0 ? ((nl0 >> 28) & 7) + 1 : 0;
                    first[y * XRes + x] = 0;
                    if (!(Walls[y / Cell * XCells + x / Cell] == PowderWall.Stasis && WallPower[y / Cell * XCells + x / Cell] < 8))
                    {
                        if (r != 0)
                        {
                            ref var part = ref Parts[Id(r)];
                            uint ruleset = (uint) part.Ctype;
                            if (ruleset < GolCount)
                            {
                                ruleset = (uint) GolRules[ruleset].Rule;
                            }
                            if (((ruleset >> (int) neighbours) & 1) == 0 && part.Tmp2 == (int) (ruleset >> 17) + 1)
                            {
                                // * Start death sequence.
                                part.Tmp2 -= 1;
                            }
                        }
                        else
                        {
                            uint golnumToCreate = 0xFFFFFFFFU;
                            uint createFromEntry = 0U;
                            uint majority = neighbours / 2 + neighbours % 2;
                            for (int l = 0; l < 5; ++l)
                            {
                                var entry = l == 0 ? nl0 : others[(y * XRes + x) * 4 + l - 1];
                                var golnum = entry & 0x001FFFFFU;
                                if (golnum == 0)
                                {
                                    break;
                                }
                                var ruleset = golnum;
                                if (golnum - 1 < GolCount)
                                {
                                    ruleset = (uint) GolRules[golnum - 1].Rule;
                                    golnum -= 1;
                                }
                                if (((ruleset >> (int) (neighbours + 8)) & 1) != 0 && ((entry >> 21) & 7) + 1 >= majority && golnum < golnumToCreate)
                                {
                                    golnumToCreate = golnum;
                                    createFromEntry = entry;
                                }
                            }
                            if (golnumToCreate != 0xFFFFFFFFU)
                            {
                                // * 0x200000: No need to look for colours, they'll be set later anyway.
                                int i = CreatePart(-1, x, y, Pt.LIFE, (int) golnumToCreate);
                                if (i >= 0)
                                {
                                    int xx = (int) ((createFromEntry >> 24) & 3);
                                    int yy = (int) ((createFromEntry >> 26) & 3);
                                    if (xx == 3) xx = -1;
                                    if (yy == 3) yy = -1;
                                    int ax = ((x - xx + XRes - 3 * Cell) % (XRes - 2 * Cell)) + Cell;
                                    int ay = ((y - yy + YRes - 3 * Cell) % (YRes - 2 * Cell)) + Cell;
                                    ref var sample = ref Parts[Id(Map[ay * XRes + ax])];
                                    Parts[i].Dcolour = sample.Dcolour;
                                    Parts[i].Tmp = sample.Tmp;
                                }
                            }
                        }
                    }
                    if (r != 0 && Parts[Id(r)].Tmp2 <= 0)
                        _golDying.Add(Id(r));

                    // Few pixels have more than one kind beside them.
                    if ((nl0 & 1U << 31) != 0)
                        Array.Clear(others, (y * XRes + x) * 4, 4);
                }
            }
        }
        foreach (var i in _golDying)
        {
            KillPart(i);
        }
    }

    /// <summary>Counts a living cell at one of its neighbours, by kind. Anything but life there is left alone.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddLife(int[] map, uint[] first, int at, uint kind)
    {
        if (map[at] != 0 && Typ(map[at]) != Pt.LIFE)
            return;

        // The count of all kinds is in bits 30 to 28, and of this kind in 23 to 21. Both start from -1.
        var entry = first[at];
        if (entry == 0)
            first[at] = kind;
        else if (((entry ^ kind) & 0x001FFFFFU) == 0)
            first[at] = entry + (1U << 28) + (1U << 21);
        else
            AddOtherLife(first, at, kind);
    }

    private void AddOtherLife(uint[] first, int at, uint kind)
    {
        // The top bit marks a pixel with more than one kind.
        first[at] = first[at] + (1U << 28) | 1U << 31;
        for (var n = at * 4; n < at * 4 + 4; n++)
        {
            if (_golOthers[n] == 0)
            {
                _golOthers[n] = kind;
                return;
            }

            if (((_golOthers[n] ^ kind) & 0x001FFFFFU) == 0)
            {
                _golOthers[n] += 1U << 21;
                return;
            }
        }
    }

    private void CheckStacking()
    {
        var elements = Elements;
        bool excessive_stacking_found = false;
        ForceStackingCheck = false;
        for (int y = 0; y < YRes; y++)
        {
            for (int x = 0; x < XRes; x++)
            {
                // Use a threshold, since some particle stacking can be normal (e.g. BIZR + FILT)
                // Setting pmap_count[y][x] > NPART means BHOL will form in that spot
                if (MapCount[y * XRes + x] > 5)
                {
                    if (Walls[y / Cell * XCells + x / Cell] == PowderWall.ElectricHole)
                    {
                        // Allow more stacking in E-hole
                        if (MapCount[y * XRes + x] > 1500)
                        {
                            MapCount[y * XRes + x] = MapCount[y * XRes + x] + MaxParticles;
                            excessive_stacking_found = true;
                        }
                    }
                    else if (MapCount[y * XRes + x] > 1500 || Random.Between(0, 1599) <= (MapCount[y * XRes + x] + 100))
                    {
                        MapCount[y * XRes + x] = MapCount[y * XRes + x] + MaxParticles;
                        excessive_stacking_found = true;
                    }
                }
            }
        }
        if (excessive_stacking_found)
        {
            for (int i = 0; i < Active; i++)
            {
                if (Parts[i].Type != 0)
                {
                    int t = Parts[i].Type;
                    int x = (int) (Parts[i].X + 0.5f);
                    int y = (int) (Parts[i].Y + 0.5f);
                    if (x >= 0 && y >= 0 && x < XRes && y < YRes && (elements[t].Properties & Props.Energy) == 0)
                    {
                        if (MapCount[y * XRes + x] >= MaxParticles)
                        {
                            if (MapCount[y * XRes + x] > MaxParticles)
                            {
                                //@ stacking -> NBHL
                                CreatePart(i, x, y, Pt.NBHL);
                                Parts[i].Temp = MaxTemp;
                                Parts[i].Tmp = MapCount[y * XRes + x] - MaxParticles;//strength of grav field
                                if (Parts[i].Tmp > 51200) Parts[i].Tmp = 51200;
                                MapCount[y * XRes + x] = MaxParticles;
                            }
                            else
                            {
                                KillPart(i);
                            }
                        }
                    }
                }
            }
        }
    }

    private void BeforeUpdate()
    {
        {
            Air.Update();
            if (AmbientHeat)
                Air.UpdateHeat();

            DispatchGravity();
            Array.Clear(GravityMass);

            if (EmpDecor > 0)
                EmpDecor -= EmpDecor / 25 + 2;
            if (EmpDecor < 0)
                EmpDecor = 0;
            EtrdCountValid = false;
            EtrdLife0Count = 0;

            CurrentTick++;

            _recountElements |= (CurrentTick % 180) == 0;
            if (_recountElements)
                Array.Clear(ElementTotals);
        }
        _brushSandColour = (int) (20.0f * Math.Sin((float) _sandColourFrame * MathF.PI / 180.0f));
        _sandColourFrame = (_sandColourFrame + 1) % 360;
        _sandColour = (int) (20.0f * Math.Sin((float) _frameCount * MathF.PI / 180.0f));

        if (GravWallChanged)
        {
            UpdateGravityMask();
            GravWallChanged = false;
        }

        RebuildMap();

        {
            // decrease wall conduction, make walls block air and ambient heat
            for (int y = 0; y < YCells; y++)
            {
                for (int x = 0; x < XCells; x++)
                {
                    if (WallPower[y * XCells + x] != 0)
                        WallPower[y * XCells + x]--;
                    Air.BlockAir[y * XCells + x] = Walls[y * XCells + x] == PowderWall.Solid || Walls[y * XCells + x] == PowderWall.Conductive || Walls[y * XCells + x] == PowderWall.BlockAir || (Walls[y * XCells + x] == PowderWall.Electric && WallPower[y * XCells + x] == 0);
                    Air.BlockHeat[y * XCells + x] = (byte) ((Air.BlockAir[y * XCells + x] || Walls[y * XCells + x] == PowderWall.Gravity) ? 0x8 : 0);
                }
            }

            // check for stacking and create BHOL if found
            if (ForceStackingCheck || Random.Chance(1, 10))
            {
                CheckStacking();
            }

            // LOVE and LOLZ element handling
            if (ElementTotals[Pt.LOVE] > 0 || ElementTotals[Pt.LOLZ] > 0)
            {
                int nx, nnx, ny, nny, r, rt;
                for (ny = 0; ny < YRes - 4; ny++)
                {
                    for (nx = 0; nx < XRes - 4; nx++)
                    {
                        r = Map[ny * XRes + nx];
                        if (r == 0)
                        {
                            continue;
                        }
                        else if ((ny < 9 || nx < 9 || ny > YRes - 7 || nx > XRes - 10) && (Parts[Id(r)].Type == Pt.LOVE || Parts[Id(r)].Type == Pt.LOLZ))
                            KillPart(Id(r));
                        else if (Parts[Id(r)].Type == Pt.LOVE)
                        {
                            _loveGrid[nx / 9, ny / 9] = true;
                        }
                        else if (Parts[Id(r)].Type == Pt.LOLZ)
                        {
                            _lolzGrid[nx / 9, ny / 9] = true;
                        }
                    }
                }
                for (nx = 9; nx <= XRes - 18; nx++)
                {
                    for (ny = 9; ny <= YRes - 7; ny++)
                    {
                        if ((_loveGrid[nx / 9, ny / 9] ? 1 : 0) == 1)
                        {
                            for ( nnx = 0; nnx < 9; nnx++)
                                for ( nny = 0; nny < 9; nny++)
                                {
                                    if (ny + nny > 0 && ny + nny < YRes && nx + nnx >= 0 && nx + nnx < XRes)
                                    {
                                        rt = Map[(ny + nny) * XRes + nx + nnx];
                                        if (rt == 0 && Love.Rules[nnx, nny] == 1)
                                            CreatePart(-1, nx + nnx, ny + nny, Pt.LOVE);
                                        else if (rt == 0)
                                            continue;
                                        else if (Parts[Id(rt)].Type == Pt.LOVE && Love.Rules[nnx, nny] == 0)
                                            KillPart(Id(rt));
                                    }
                                }
                        }
                        _loveGrid[nx / 9, ny / 9] = false;
                        if ((_lolzGrid[nx / 9, ny / 9] ? 1 : 0) == 1)
                        {
                            for ( nnx = 0; nnx < 9; nnx++)
                                for ( nny = 0; nny < 9; nny++)
                                {
                                    if (ny + nny > 0 && ny + nny < YRes && nx + nnx >= 0 && nx + nnx < XRes)
                                    {
                                        rt = Map[(ny + nny) * XRes + nx + nnx];
                                        if (rt == 0 && Lolz.Rules[nny, nnx] == 1)
                                            CreatePart(-1, nx + nnx, ny + nny, Pt.LOLZ);
                                        else if (rt == 0)
                                            continue;
                                        else if (Parts[Id(rt)].Type == Pt.LOLZ && Lolz.Rules[nny, nnx] == 0)
                                            KillPart(Id(rt));
                                    }
                                }
                        }
                        _lolzGrid[nx / 9, ny / 9] = false;
                    }
                }
            }

            // make WIRE work
            if (ElementTotals[Pt.WIRE] > 0)
            {
                for (int nx = 0; nx < XRes; nx++)
                {
                    for (int ny = 0; ny < YRes; ny++)
                    {
                        int r = Map[ny * XRes + nx];
                        if (r == 0)
                            continue;
                        if (Parts[Id(r)].Type == Pt.WIRE)
                            Parts[Id(r)].Tmp = Parts[Id(r)].Ctype;
                    }
                }
            }

            // update PPIP tmp?
            if (PoweredPipeChanged)
            {
                for (int i = 0; i < Active; i++)
                {
                    if (Parts[i].Type == Pt.PPIP)
                    {
                        Parts[i].Tmp |= (int) (((uint) Parts[i].Tmp & 0xE0000000) >> 3);
                        Parts[i].Tmp &= (int) (~0xE0000000);
                    }
                }
                PoweredPipeChanged = false;
            }

            // Simulate GoL
            // GSPEED is frames per generation
            if (ElementTotals[Pt.LIFE] > 0 && ++_golTimer >= GolSpeed)
            {
                SimulateGoL();
            }

            // wifi channel reseting
            if (WirelessTimer > 0)
            {
                for (int q = 0; q < (int) (MaxTemp - 73.15f) / 100 + 2; q++)
                {
                    Wireless[q, 0] = Wireless[q, 1];
                    Wireless[q, 1] = 0;
                }
                WirelessTimer--;
            }

            // particle update happens right after this function (called separately)
        }
    }
}
