// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/CRMC.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Crmc
{
    public static PowderElement Define() => new()
    {
        Name = "CRMC",
        Colour = 0xD6D1D4,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.00f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 35,
        Properties = Props.Solid | Props.NeutronPass,
        HighTemperature = 2887.15f,
        HighTemperatureTransition = SpecialTransition,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        float origTemp = parts[i].Temp;
        //@ CRMC -> CLST
        if (sim.Air.Pressure[y / Cell * XCells + x / Cell] < -30.0f)
            sim.CreatePart(i, x, y, Pt.CLST);
        parts[i].Temp = origTemp;
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int z = (cpart.Tmp2 - 2) * 8;
        look.Red += z;
        look.Green += z;
        look.Blue += z;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Tmp2 = sim.Random.Between(0, 4);
    }
}
