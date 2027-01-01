// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/RFRG.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Rfrg
{
    public static PowderElement Define() => new()
    {
        Name = "RFRG",
        Colour = 0x72D2D4,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 1.2f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.1f,
        Gravity = 0.0f,
        Diffusion = 1.3f,
        HotAir = 0.0001f * Cfds,
        Hardness = 21,
        Weight = 1,
        HeatConduct = 3,
        Properties = Props.Gas | Props.Deadly,
        HighPressure = 2,
        HighPressureTransition = Pt.RFGL,
        Update = Rfrg.Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        float new_pressure = sim.Air.Pressure[y / Cell * XCells + x / Cell];
        // tmp holds the bits of a float.
        float old_pressure = BitConverter.Int32BitsToSingle(parts[i].Tmp);
        if (float.IsNaN(old_pressure))
        {
            parts[i].Tmp = BitConverter.SingleToInt32Bits(new_pressure);
            return false;
        }

        // * 0 bar seems to be pressure value -256 in TPT, see Air.cpp. Also, 1 bar seems to be pressure value 0.
        //   With those two values we can set up our pressure scale which states that ... the highest pressure
        //   we can achieve in TPT is 2 bar. That's not particularly realistic, but good enough for TPT.

        parts[i].Temp = Restrict(parts[i].Temp * ((new_pressure + 257.0f) / (old_pressure + 257.0f)), 0, MaxTemp);
        parts[i].Tmp = BitConverter.SingleToInt32Bits(new_pressure);
        return false;
    }
}
