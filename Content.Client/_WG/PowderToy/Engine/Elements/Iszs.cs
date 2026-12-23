// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/ISZS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Iszs
{
    public static PowderElement Define() => new()
    {
        Name = "ISZS",
        Colour = 0x662089,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = -0.0007f * Cfds,
        Meltable = 1,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.PhotonPass,
        HighTemperature = 300.0f,
        HighTemperatureTransition = Pt.ISOZ,
        Update = Update,
        Default =
        {
            Temp = 140.00f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        float rr, rrr;
        if (sim.Random.Chance(1, 200) && sim.Random.Chance((int) (-4.0f * sim.Air.Pressure[y / Cell * XCells + x / Cell]), 1000))
        {
            //@ ISZS -> PHOT
            sim.CreatePart(i, x, y, Pt.PHOT);
            rr = sim.Random.Between(128, 355) / 127.0f;
            rrr = sim.Random.Between(0, 359) * MathF.PI / 180.0f;
            parts[i].Vx = rr * Cos(rrr);
            parts[i].Vy = rr * Sin(rrr);
        }
        return false;
    }
}
