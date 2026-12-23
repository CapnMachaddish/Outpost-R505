// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PIPE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderTables;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Pipe
{
    public static PowderElement Define() => new()
    {
        Name = "PIPE",
        Colour = 0x444444,
        MenuVisible = true,
        MenuSection = PowderMenu.Force,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.LifeDec,
        CarriesTypeIn = 1U << FieldCtype,
        HighPressure = 10.0f,
        HighPressureTransition = Pt.BRMT,
        Update = Pipe.Update,
        Graphics = Pipe.Graphics,
        Default =
        {
            Temp = 295.15f,
            Life = 60,
        },
    };

    private const int PpipTmpflagReversed = 0x01000000;
    private const int PpipTmpflagPaused = 0x02000000;
    private const int PpipTmpflagTriggerReverse = 0x04000000;
    private const int PpipTmpflagTriggerOff = 0x08000000;
    private const int PpipTmpflagTriggerOn = 0x10000000;
    private const int PpipTmpflagTriggers = 0x1C000000;

    public static uint PrevColor(uint flags)
    {
        uint color = flags & PflagColors;
        if (color == PflagColorRed)
            return PflagColorGreen;
        else if (color == PflagColorGreen)
            return PflagColorBlue;
        else if (color == PflagColorBlue)
            return PflagColorRed;
        return PflagColorRed;
    }

    public static uint NextColor(uint flags)
    {
        uint color = flags & PflagColors;
        if (color == PflagColorRed)
            return PflagColorBlue;
        else if (color == PflagColorBlue)
            color = PflagColorGreen;
        else if (color == PflagColorGreen)
            return PflagColorRed;
        return PflagColorGreen;
    }

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        if (parts[i].Ctype != 0 && !elements[Typ(parts[i].Ctype)].Enabled)
            parts[i].Ctype = 0;
        if ((parts[i].Tmp & PpipTmpflagTriggers) != 0)
        {
            int pause_changed = 0;
            if ((parts[i].Tmp & PpipTmpflagTriggerOn) != 0) // TRIGGER_ON overrides TRIGGER_OFF
            {
                if ((parts[i].Tmp & PpipTmpflagPaused) != 0)
                    pause_changed = 1;
                parts[i].Tmp &= ~PpipTmpflagPaused;
            }
            else if ((parts[i].Tmp & PpipTmpflagTriggerOff) != 0)
            {
                if ((parts[i].Tmp & PpipTmpflagPaused) == 0)
                    pause_changed = 1;
                parts[i].Tmp |= PpipTmpflagPaused;
            }
            if (pause_changed != 0)
            {
                for (var rx = -2; rx <= 2; rx++)
                {
                    for (var ry = -2; ry <= 2; ry++)
                    {
                        if (rx != 0 || ry != 0)
                        {
                            var r = pmap[(y + ry) * XRes + x + rx];
                            if (Typ(r) == Pt.BRCK)
                            {
                                if ((parts[i].Tmp & PpipTmpflagPaused) != 0)
                                    parts[Id(r)].Tmp = 0;
                                else
                                    parts[Id(r)].Tmp = 1; //make surrounding BRCK glow
                            }
                        }
                    }
                }
            }

            if ((parts[i].Tmp & PpipTmpflagTriggerReverse) != 0)
            {
                parts[i].Tmp ^= PpipTmpflagReversed;
                // Switch colors so it goes in reverse
                if ((parts[i].Tmp & PflagColors) != PflagColorGreen)
                    parts[i].Tmp ^= PflagColorGreen;
                if ((parts[i].Tmp & 0x100) != 0) //Switch one pixel pipe direction
                {
                    int coords = (parts[i].Tmp >> 13) & 0xF;
                    int coords2 = (parts[i].Tmp >> 9) & 0xF;
                    parts[i].Tmp &= ~0x1FE00;
                    parts[i].Tmp |= coords << 9;
                    parts[i].Tmp |= coords2 << 13;
                }
            }

            parts[i].Tmp &= ~PpipTmpflagTriggers;
        }
        if ((parts[i].Tmp & PflagColors) != 0 && (parts[i].Tmp & PpipTmpflagPaused) == 0)
        {
            if (parts[i].Life == 3)
            {
                int lastneighbor = -1;
                int neighborcount = 0;
                int count = 0;
                bool heatPipe = false;
                // make automatic pipe pattern
                for (var rx = -1; rx <= 1; rx++)
                {
                    for (var ry = -1; ry <= 1; ry++)
                    {
                        if (rx != 0 || ry != 0)
                        {
                            count++;
                            var r = pmap[(y + ry) * XRes + x + rx];
                            if (r == 0)
                                continue;
                            if (Typ(r) == Pt.HEAC)
                            {
                                heatPipe = true;
                                continue;
                            }
                            if (Typ(r) != Pt.PIPE && Typ(r) != Pt.PPIP)
                                continue;
                            uint next = NextColor((uint) parts[i].Tmp);
                            uint prev = PrevColor((uint) parts[i].Tmp);
                            if ((parts[Id(r)].Tmp & PflagInitializing) != 0)
                            {
                                parts[Id(r)].Tmp |= (int) next;
                                parts[Id(r)].Tmp &= ~PflagInitializing;
                                parts[Id(r)].Life = 6;
                                // Is a single pixel pipe
                                if ((parts[i].Tmp & 0x100) != 0)
                                {
                                    // Will transfer to a single pixel pipe
                                    parts[Id(r)].Tmp |= 0x200;
                                    // Coords of where it came from
                                    parts[Id(r)].Tmp |= (count - 1) << 10;
                                    parts[i].Tmp |= (8 - count) << 14;
                                    parts[i].Tmp |= 0x2000;
                                }
                                neighborcount++;
                                lastneighbor = Id(r);
                            }
                            else if ((uint) (parts[Id(r)].Tmp & PflagColors) != prev)
                            {
                                neighborcount++;
                                lastneighbor = Id(r);
                            }
                        }
                    }
                }
                if (neighborcount == 1)
                    parts[lastneighbor].Tmp |= 0x100;
                if (heatPipe)
                    Ppip.FloodTrigger(sim, x, y, Pt.HEAC);
            }
            else
            {
                if ((parts[i].Flags & PflagNormalspeed) != 0)//skip particle push to prevent particle number being higher causing speed up
                {
                    parts[i].Flags &= ~PflagNormalspeed;
                }
                else
                {
                    PushParticle(sim, i, 0, i);
                }

                if (nt != 0)//there is something besides PIPE around current particle
                {
                    var rndstore = sim.Random.Gen();
                    var rnd = rndstore & 7;
                    var rx = PipeOffsets[rnd].X;
                    var ry = PipeOffsets[rnd].Y;
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (surroundSpace != 0 && r == 0 && Typ(parts[i].Ctype) != 0)  //creating at end
                    {
                        var np = sim.CreatePart(-1, x + rx, y + ry, Typ(parts[i].Ctype));
                        if (np != -1)
                        {
                            Pipe.TransferPipeToPart(sim, ref parts[i], ref parts[np], false);
                        }
                    }
                    //try eating particle at entrance
                    else if (Typ(parts[i].Ctype) == 0 && (elements[Typ(r)].Properties & (Props.Powder | Props.Liquid | Props.Gas | Props.Energy)) != 0)
                    {
                        if (Typ(r) == Pt.SOAP)
                            Soap.Detach(sim, Id(r));
                        Pipe.TransferPartToPipe(sim, ref parts[Id(r)], ref parts[i]);
                        sim.KillPart(Id(r));
                    }
                    else if (Typ(parts[i].Ctype) == 0 && Typ(r) == Pt.STOR && sim.IsElement(parts[Id(r)].Tmp) && (elements[parts[Id(r)].Tmp].Properties & (Props.Powder | Props.Liquid | Props.Gas | Props.Energy)) != 0)
                    {
                        // STOR stores properties in the same places as PIPE does
                        TransferPipeToPipe(sim, ref parts[Id(r)], ref parts[i], true);
                    }
                }
            }
        }
        else if ((parts[i].Tmp & (PflagColors | PflagInitializing)) == 0 && parts[i].Life <= 10)
        {
            // make a border
            for (var rx = -2; rx <= 2; rx++)
            {
                for (var ry = -2; ry <= 2; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                        {
                            // BRCK border
                            //@ PIPE -> PIPE + BRCK
                            int index = sim.CreatePart(-1, x + rx, y + ry, Pt.BRCK);
                            if (parts[i].Type == Pt.PPIP && index != -1)
                                parts[index].Tmp = 1;
                        }
                    }
                }
            }
            if (parts[i].Life <= 1)
                parts[i].Tmp |= PflagInitializing;
        }
        // Wait for empty space before starting to generate automatic pipe pattern
        else if ((parts[i].Tmp & PflagInitializing) != 0)
        {
            if (parts[i].Life == 0)
            {
                for (var rx = -1; rx <= 1; rx++)
                {
                    for (var ry = -1; ry <= 1; ry++)
                    {
                        if (rx != 0 || ry != 0)
                        {
                            if (pmap[(y + ry) * XRes + x + rx] == 0 && sim.Walls[(y + ry) / Cell * XCells + (x + rx) / Cell] != PowderWall.AllowAir && sim.Walls[(y + ry) / Cell * XCells + (x + rx) / Cell] != PowderWall.Solid && sim.Walls[(y + ry) / Cell * XCells + (x + rx) / Cell] != PowderWall.Conductive && (sim.Walls[(y + ry) / Cell * XCells + (x + rx) / Cell] != PowderWall.Electric || sim.WallPower[(y + ry) / Cell * XCells + (x + rx) / Cell] != 0))
                                parts[i].Life = 50;
                        }
                    }
                }
            }
            else if (parts[i].Life == 5)//check for beginning of pipe single pixel
            {
                int issingle = 1;
                for (var rx = -1; rx <= 1; rx++)
                {
                    for (var ry = -1; ry <= 1; ry++)
                    {
                        if (rx != 0 || ry != 0)
                        {
                            var r = pmap[(y + ry) * XRes + x + rx];
                            if ((Typ(r) == Pt.PIPE || Typ(r) == Pt.PPIP) && parts[i].Life != 0)
                                issingle = 0;
                        }
                    }
                }
                if (issingle != 0)
                    parts[i].Tmp |= 0x100;
            }
            else if (parts[i].Life == 2)
            {
                parts[i].Tmp |= PflagColorRed;
                parts[i].Tmp &= ~PflagInitializing;
                parts[i].Life = 6;
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        var elements = ren.Sim.Elements;
        int t = Typ(cpart.Ctype);
        if (t > 0 && t < ElementCount && elements[t].Enabled)
        {
            if (t == Pt.STKM || t == Pt.STKM2 || t == Pt.FIGH)
                return;
            // Draw the particle inside as itself.
            Rgb colour = elements[t].Colour;
            look.Red = colour.Red;
            look.Green = colour.Green;
            look.Blue = colour.Blue;
            Particle inside = default;
            PropsPipeToPart(ren.Sim, ref cpart, ref inside, false);
            var graphics = elements[t].Graphics;
            if (graphics != null)
                graphics(ren, ref inside, nx, ny, ref look);
            else
                PowderElements.DefaultGraphics(ren, ref inside, nx, ny, ref look);
        }
        else
        {
            switch (cpart.Tmp & PflagColors)
            {
            case PflagColorRed:
                look.Red = 50;
                look.Green = 1;
                look.Blue = 1;
                break;
            case PflagColorGreen:
                look.Red = 1;
                look.Green = 50;
                look.Blue = 1;
                break;
            case PflagColorBlue:
                look.Red = 1;
                look.Green = 1;
                look.Blue = 50;
                break;
            default:
                break;
            }
        }
    }

    public static void PropsPipeToPart(PowderSimulation sim, ref Particle pipe, ref Particle part, bool Stor)
    {
        var elements = sim.Elements;
        // STOR also calls this function to move particles from STOR to PRTI
        // PIPE was changed, so now PIPE and STOR don't use the same particle storage format
        if (Stor)
        {
            part.Type = Typ(pipe.Tmp);
        }
        else
        {
            part.Type = Typ(pipe.Ctype);
        }
        part.Temp = pipe.Temp;
        part.Life = pipe.Tmp2;
        part.Tmp = pipe.Tmp3;
        part.Ctype = pipe.Tmp4;

        if ((elements[part.Type].Properties & Props.Energy) == 0)
        {
            part.Vx = 0.0f;
            part.Vy = 0.0f;
        }
        part.Tmp2 = 0;
        part.Flags = 0;
        part.Dcolour = 0;
    }

    public static void TransferPipeToPart(PowderSimulation sim, ref Particle pipe, ref Particle part, bool Stor)
    {
        PropsPipeToPart(sim, ref pipe, ref part, Stor);
        if (Stor)
        {
            pipe.Tmp = 0;
        }
        else
        {
            pipe.Ctype = 0;

            // If deco originated from particle, and not PIPE, then copy it
            if ((pipe.Tmp & PflagParticleDeco) != 0)
            {
                part.Dcolour = pipe.Dcolour;
                pipe.Dcolour = 0;
            }
        }
    }

    public static void TransferPartToPipe(PowderSimulation sim, ref Particle part, ref Particle pipe)
    {
        pipe.Ctype = part.Type;

        if ((pipe.Tmp & PflagCanConduct) == 0)
            pipe.Temp = part.Temp;
        else
        {
            var elements = sim.Elements;
            var c_pipe = elements[pipe.Type].HeatCapacity;
            var c_part = elements[part.Type].HeatCapacity;

            pipe.Temp = (c_part * part.Temp + c_pipe * pipe.Temp) / (c_part + c_pipe);
        }

        pipe.Tmp2 = part.Life;
        pipe.Tmp3 = part.Tmp;
        pipe.Tmp4 = part.Ctype;

        if (part.Dcolour != 0 && pipe.Dcolour == 0)
        {
            pipe.Dcolour = part.Dcolour;
            pipe.Tmp |= PflagParticleDeco;
        }
    }

    public static void TransferPipeToPipe(PowderSimulation sim, ref Particle src, ref Particle dest, bool Stor)
    {
        // STOR to PIPE
        if (Stor)
        {
            dest.Ctype = src.Tmp;
            src.Tmp = 0;
        }
        else
        {
            dest.Ctype = src.Ctype;
            src.Ctype = 0;

            if ((src.Tmp & PflagParticleDeco) != 0)
            {
                // Even if source pipe has particle deco, don't override existing pipe deco. Just delete source deco only.
                if (dest.Dcolour == 0)
                {
                    dest.Dcolour = src.Dcolour;
                    dest.Tmp |= PflagParticleDeco;
                }
                src.Dcolour = 0;
                src.Tmp &= ~PflagParticleDeco;
            }
        }

        if ((dest.Tmp & PflagCanConduct) == 0)
            dest.Temp = src.Temp;
        else
        {
            var elements = sim.Elements;
            var src_ctype = src.Ctype;
            var c_src = (0 < src_ctype && src_ctype < ElementCount) ? elements[src_ctype].HeatCapacity : 1.0f;
            var c_dest = elements[dest.Type].HeatCapacity;

            dest.Temp = (c_src * src.Temp + c_dest * dest.Temp) / (c_src + c_dest);
        }

        dest.Tmp2 = src.Tmp2;
        dest.Tmp3 = src.Tmp3;
        dest.Tmp4 = src.Tmp4;
    }

    public static void PushParticle(PowderSimulation sim, int i, int count, int original)
    {
        uint notctype = NextColor((uint) sim.Parts[i].Tmp);
        if (Typ(sim.Parts[i].Ctype) == 0 || count >= 2)//don't push if there is nothing there, max speed of 2 per frame
            return;
        var x = (int) (sim.Parts[i].X + 0.5f);
        var y = (int) (sim.Parts[i].Y + 0.5f);
        if ( (sim.Parts[i].Tmp & 0x200) == 0 )
        {
            //normal random push
            var rndstore = sim.Random.Gen();
            // RAND_MAX is at least 32767 on all platforms i.e. pow(8,5)-1
            // so can go 5 cycles without regenerating rndstore
            // (although now we use our own randomizer so maybe should reevaluate all the rndstore usages in every element)
            for (var q = 0; q < 3; q++)//try to push 3 times
            {
                var rnd = rndstore & 7;
                rndstore = rndstore >> 3;
                var rx = PipeOffsets[rnd].X;
                var ry = PipeOffsets[rnd].Y;
                var r = sim.Map[(y + ry) * XRes + x + rx];
                if (r == 0)
                    continue;
                else if ((Typ(r) == Pt.PIPE || Typ(r) == Pt.PPIP) && (uint) (sim.Parts[Id(r)].Tmp & PflagColors) != notctype && Typ(sim.Parts[Id(r)].Ctype) == 0)
                {
                    TransferPipeToPipe(sim, ref sim.Parts[i], ref sim.Parts[Id(r)], false);
                    if (Id(r) > original)
                        sim.Parts[Id(r)].Flags |= PflagNormalspeed;//skip particle push, normalizes speed
                    count++;
                    PushParticle(sim, Id(r), count, original);
                }
                else if (Typ(r) == Pt.PRTI) //Pass particles into PRTI for a pipe speed increase
                {
                    int portaltmp = sim.Parts[Id(r)].Tmp;
                    if (portaltmp >= Channels)
                        portaltmp = Channels - 1;
                    else if (portaltmp < 0)
                        portaltmp = 0;
                    for (int nnx = 0; nnx < 80; nnx++)
                        if (sim.Portals[portaltmp, count, nnx].Type == 0)
                        {
                            Pipe.TransferPipeToPart(sim, ref sim.Parts[i], ref sim.Portals[portaltmp, count, nnx], false);
                            count++;
                            break;
                        }
                }
            }
        }
        else //predefined 1 pixel thick pipe movement
        {
            int coords = 7 - ((sim.Parts[i].Tmp >> 10) & 7);
            var r = sim.Map[(y + PipeOffsets[coords].Y) * XRes + x + PipeOffsets[coords].X];
            if ((Typ(r) == Pt.PIPE || Typ(r) == Pt.PPIP) && (uint) (sim.Parts[Id(r)].Tmp & PflagColors) != notctype && Typ(sim.Parts[Id(r)].Ctype) == 0)
            {
                TransferPipeToPipe(sim, ref sim.Parts[i], ref sim.Parts[Id(r)], false);
                if (Id(r) > original)
                    sim.Parts[Id(r)].Flags |= PflagNormalspeed;//skip particle push, normalizes speed
                count++;
                PushParticle(sim, Id(r), count, original);
            }
            else if (Typ(r) == Pt.PRTI) //Pass particles into PRTI for a pipe speed increase
            {
                int portaltmp = sim.Parts[Id(r)].Tmp;
                if (portaltmp >= Channels)
                    portaltmp = Channels - 1;
                else if (portaltmp < 0)
                    portaltmp = 0;
                for (int nnx = 0; nnx < 80; nnx++)
                    if (sim.Portals[portaltmp, count, nnx].Type == 0)
                    {
                        Pipe.TransferPipeToPart(sim, ref sim.Parts[i], ref sim.Portals[portaltmp, count, nnx], false);
                        count++;
                        break;
                    }
            }
            else if (r == 0) //Move particles out of pipe automatically, much faster at ends
            {
                var rx = PipeOffsets[coords].X;
                var ry = PipeOffsets[coords].Y;
                var np = sim.CreatePart(-1, x + rx, y + ry, Typ(sim.Parts[i].Ctype));
                if (np != -1)
                {
                    Pipe.TransferPipeToPart(sim, ref sim.Parts[i], ref sim.Parts[np], false);
                }
            }
        }
    }
}
