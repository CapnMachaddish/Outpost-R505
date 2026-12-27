// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/ISOZ.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Isoz
{
    public static PowderElement Define() => new()
    {
        Name = "ISOZ",
        Colour = 0xAA30D0,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.6f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Hardness = 0,
        Weight = 24,
        HeatConduct = 29,
        Properties = Props.Liquid | Props.NeutronPenetrate | Props.PhotonPass,
        LowTemperature = 160.0f,
        LowTemperatureTransition = Pt.ISZS,
        Update = Update,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        float rr, rrr;
        if (sim.Random.Chance(1, 200) && sim.Random.Chance((int) (-4.0f * sim.Air.Pressure[y / Cell * XCells + x / Cell]), 1000))
        {
            //@ ISOZ -> PHOT
            sim.CreatePart(i, x, y, Pt.PHOT);
            rr = sim.Random.Between(128, 355) / 127.0f;
            rrr = sim.Random.Between(0, 359) * MathF.PI / 180.0f;
            parts[i].Vx = rr * Cos(rrr);
            parts[i].Vy = rr * Sin(rrr);
        }
        return false;
    }
}
