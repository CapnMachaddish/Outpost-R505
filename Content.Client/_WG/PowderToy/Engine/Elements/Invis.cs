// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/INVIS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Invis
{
    public static PowderElement Define() => new()
    {
        Name = "INVS",
        Colour = 0x00CCCC,
        MenuVisible = true,
        MenuSection = PowderMenu.Sensor,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 15,
        Weight = 100,
        HeatConduct = 164,
        Properties = Props.Solid | Props.NeutronPass | Props.PhotonPass,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        float pressureResistance = 0.0f;
        if (parts[i].Tmp > 0)
            pressureResistance = (float) parts[i].Tmp;
        else
            pressureResistance = 4.0f;

        if (sim.Air.Pressure[y / Cell * XCells + x / Cell] < -pressureResistance || sim.Air.Pressure[y / Cell * XCells + x / Cell] > pressureResistance)
            parts[i].Tmp2 = 1;
        else
            parts[i].Tmp2 = 0;
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        //pv[ny/CELL][nx/CELL]>4.0f || pv[ny/CELL][nx/CELL]<-4.0f
        if (cpart.Tmp2 != 0)
        {
            look.Alpha = 100;
            look.Red = 15;
            look.Green = 0;
            look.Blue = 150;
            look.Mode = PixelMode.Blend;
        }
    }
}
