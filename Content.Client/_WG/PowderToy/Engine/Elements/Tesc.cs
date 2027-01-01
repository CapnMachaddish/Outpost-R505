// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/TESC.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Tesc
{
    public static PowderElement Define() => new()
    {
        Name = "TESC",
        Colour = 0x707040,
        MenuVisible = true,
        MenuSection = PowderMenu.Elec,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.Conducts | Props.LifeDec | Props.HotGlow,
        Create = Create,
    };

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        if (v >= 0)
        {
            sim.Parts[i].Tmp = v;
            if (sim.Parts[i].Tmp > 300)
                sim.Parts[i].Tmp = 300;
        }
    }
}
