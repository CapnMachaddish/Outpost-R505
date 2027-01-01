// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PPIP.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderTables;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Ppip
{
    public static PowderElement Define() => new()
    {
        Name = "PPIP",
        Colour = 0x444466,
        MenuVisible = true,
        MenuSection = PowderMenu.Powered,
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
        Update = Pipe.Update,
        Graphics = Pipe.Graphics,
        Default =
        {
            Temp = 295.15f,
            Life = 60,
        },
    };

    // parts[].tmp flags
    // trigger flags to be processed this frame (trigger flags for next frame are shifted 3 bits to the left):
    private const int PpipTmpflagTriggerOn = 0x10000000;
    private const int PpipTmpflagTriggerOff = 0x08000000;
    private const int PpipTmpflagTriggerReverse = 0x04000000;
    // 0x000000FF element
    // 0x00000100 is single pixel pipe
    // 0x00000200 will transfer like a single pixel pipe when in forward mode
    // 0x00001C00 forward single pixel pipe direction
    // 0x00002000 will transfer like a single pixel pipe when in reverse mode
    // 0x0001C000 reverse single pixel pipe direction

    public static void FloodTrigger(PowderSimulation sim, int x, int y, int sparkedBy)
    {
        var pending = new CoordStack();
        int x1, x2;

        var parts = sim.Parts;
        var pmap = sim.Map;
        int t = Typ(pmap[y * XRes + x]);
        if (t != Pt.PIPE && t != Pt.PPIP)
            return;

        // Separate flags for on and off in case PPIP is sparked by PSCN and NSCN on the same frame
        // - then PSCN can override NSCN and behaviour is not dependent on particle order
        int prop = 0;
        if (sparkedBy == Pt.PSCN) prop = PpipTmpflagTriggerOn << 3;
        else if (sparkedBy == Pt.NSCN) prop = PpipTmpflagTriggerOff << 3;
        else if (sparkedBy == Pt.INST) prop = PpipTmpflagTriggerReverse << 3;
        else if (sparkedBy == Pt.HEAC) prop = PflagCanConduct; // Special case for HEAC near pipe

        if (prop == 0 || (t != Pt.PPIP && sparkedBy != Pt.HEAC) || (parts[Id(pmap[y * XRes + x])].Tmp & prop) != 0)
            return;

        pending.Push(x, y);

        do
        {
            pending.Pop(out x, out y);
            x1 = x2 = x;
            // go left as far as possible
            while (x1 >= Cell)
            {
                if (Typ(pmap[y * XRes + x1 - 1]) != t)
                {
                    break;
                }
                x1--;
            }
            // go right as far as possible
            while (x2 < XRes - Cell)
            {
                if (Typ(pmap[y * XRes + x2 + 1]) != t)
                {
                    break;
                }
                x2++;
            }
            // fill span
            for (x = x1; x <= x2; x++)
            {
                if ((parts[Id(pmap[y * XRes + x])].Tmp & prop) == 0 && sparkedBy != Pt.HEAC)
                    sim.PoweredPipeChanged = true;
                parts[Id(pmap[y * XRes + x])].Tmp |= prop;
            }

            // add adjacent pixels to stack
            // +-1 to x limits to include diagonally adjacent pixels
            // Don't need to check x bounds here, because already limited to [CELL, XRES-CELL]
            if (y >= Cell + 1)
                for (x = x1 - 1; x <= x2 + 1; x++)
                if (Typ(pmap[(y - 1) * XRes + x]) == t && (parts[Id(pmap[(y - 1) * XRes + x])].Tmp & prop) == 0)
                {
                    pending.Push(x, y - 1);
                }
            if (y < YRes - Cell - 1)
                for (x = x1 - 1; x <= x2 + 1; x++)
                    if (Typ(pmap[(y + 1) * XRes + x]) == t && (parts[Id(pmap[(y + 1) * XRes + x])].Tmp & prop) == 0)
                    {
                        pending.Push(x, y + 1);
                    }
        } while (pending.Count > 0);
    }
}
