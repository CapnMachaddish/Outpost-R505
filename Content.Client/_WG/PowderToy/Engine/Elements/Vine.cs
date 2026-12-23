// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/VINE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Vine
{
    public static PowderElement Define() => new()
    {
        Name = "VINE",
        Colour = 0x079A00,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.95f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Flammable = 20,
        Hardness = 10,
        Weight = 100,
        HeatConduct = 65,
        Properties = Props.Solid,
        HighTemperature = 573.0f,
        HighTemperatureTransition = Pt.FIRE,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Tmp = 1,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int rndstore = (int) sim.Random.Gen();
        var rx = (rndstore % 3) - 1;
        rndstore >>= 2;
        var ry = (rndstore % 3) - 1;
        rndstore >>= 2;
        if (rx != 0 || ry != 0)
        {
            var r = pmap[(y + ry) * XRes + x + rx];
            //@ VINE -> PLNT
            if ((rndstore % 15) == 0)
                sim.PartChangeType(i, x, y, Pt.PLNT);
            else if (r == 0)
            {
                var np = sim.CreatePart(-1, x + rx, y + ry, Pt.VINE);
                if (np < 0) return false;
                parts[np].Temp = parts[i].Temp;
                sim.PartChangeType(i, x, y, Pt.PLNT);
            }
        }
        if (parts[i].Temp > 350 && parts[i].Temp > parts[i].Tmp2)
            parts[i].Tmp2 = (int) parts[i].Temp;
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        float maxtemp = Max((float) cpart.Tmp2, cpart.Temp);
        if (maxtemp > 300)
        {
            look.Red += (int) Restrict((maxtemp - 300) / 5, 0, 58);
            look.Green -= (int) Restrict((maxtemp - 300) / 2, 0, 102);
            look.Blue += (int) Restrict((maxtemp - 300) / 5, 0, 70);
        }
        if (maxtemp < 273)
        {
            look.Green += (int) Restrict((273 - maxtemp) / 4, 0, 255);
            look.Blue += (int) Restrict((float) ((273 - maxtemp) / 1.5), 0, 255);
        }
    }
}
