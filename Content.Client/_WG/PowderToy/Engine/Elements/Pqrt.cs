// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PQRT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Pqrt
{
    public static PowderElement Define() => new()
    {
        Name = "PQRT",
        Colour = 0x88BBBB,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = 0.4f,
        AirDrag = 0.04f * Cfds,
        AirLoss = 0.94f,
        Loss = 0.95f,
        Collision = -0.1f,
        Gravity = 0.27f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 0,
        Weight = 90,
        HeatConduct = 3,
        Properties = Props.Powder | Props.PhotonPass | Props.HotGlow,
        HighTemperature = 2573.15f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Qrtz.Update,
        Graphics = Qrtz.Graphics,
        Create = Create,
    };

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Tmp2 = sim.Random.Between(0, 10);
    }
}
