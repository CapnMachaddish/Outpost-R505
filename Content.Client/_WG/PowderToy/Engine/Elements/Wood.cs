// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/WOOD.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Wood
{
    public static PowderElement Define() => new()
    {
        Name = "WOOD",
        Colour = 0xC0A040,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Flammable = 20,
        Hardness = 16,
        Weight = 100,
        HeatConduct = 164,
        Properties = Props.Solid | Props.NeutronPenetrate,
        HighTemperature = 873.0f,
        HighTemperatureTransition = Pt.FIRE,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        if (parts[i].Temp > 450 && parts[i].Temp > parts[i].Tmp)
            parts[i].Tmp = (int) parts[i].Temp;

        if (parts[i].Temp > 773.0f && sim.Air.Pressure[y / Cell * XCells + x / Cell] <= -10.0f)
        {
            float temp = parts[i].Temp;
            //@ WOOD -> BCOL
            sim.CreatePart(i, x, y, Pt.BCOL);
            parts[i].Temp = temp;
        }

        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        float maxtemp = Max((float) cpart.Tmp, cpart.Temp);
        if (maxtemp > 400)
        {
            look.Red -= (int) Restrict((maxtemp - 400) / 3, 0, 172);
            look.Green -= (int) Restrict((maxtemp - 400) / 4, 0, 140);
            look.Blue -= (int) Restrict((maxtemp - 400) / 20, 0, 44);
        }
        if (maxtemp < 273)
        {
            look.Red -= (int) Restrict((273 - maxtemp) / 5, 0, 40);
            look.Green += (int) Restrict((273 - maxtemp) / 4, 0, 40);
            look.Blue += (int) Restrict((float) ((273 - maxtemp) / 1.5), 0, 150);
        }
    }
}
