// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/DCEL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Dcel
{
    public static PowderElement Define() => new()
    {
        Name = "DCEL",
        Colour = 0x99CC00,
        MenuVisible = true,
        MenuSection = PowderMenu.Force,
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
        Properties = Props.Solid,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        float multiplier = 1.0f / 1.1f;
        if (parts[i].Life != 0)
        {
            multiplier = 1.0f - ((parts[i].Life > 100 ? 100 : (parts[i].Life < 0 ? 0 : parts[i].Life)) / 100.0f);
        }
        parts[i].Tmp = 0;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if ((rx != 0 || ry != 0) && !(rx != 0 && ry != 0))
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if ((elements[Typ(r)].Properties & (Props.Powder | Props.Liquid | Props.Gas | Props.Energy)) != 0)
                    {
                        parts[Id(r)].Vx *= multiplier;
                        parts[Id(r)].Vy *= multiplier;
                        parts[i].Tmp = 1;
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Tmp != 0)
            look.Mode |= PixelMode.Glow;
    }
}
