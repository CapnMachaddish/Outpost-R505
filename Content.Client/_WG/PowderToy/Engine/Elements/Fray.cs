// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FRAY.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Fray
{
    public static PowderElement Define() => new()
    {
        Name = "FRAY",
        Colour = 0x00BBFF,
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
        HeatConduct = 0,
        Properties = Props.Solid,
        Update = Update,
        Default =
        {
            Temp = 20.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int curlen;
        if (parts[i].Tmp > 0)
            curlen = parts[i].Tmp;
        else
            curlen = 10;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.SPRK)
                    {
                        for (int nxx = 0, nyy = 0, nxi = rx * -1, nyi = ry * -1, len = 0; ; nyy += nyi, nxx += nxi, len++)
                        {
                            if (!(x + nxi + nxx < XRes && y + nyi + nyy < YRes && x + nxi + nxx >= 0 && y + nyi + nyy >= 0) || len > curlen)
                            {
                                break;
                            }
                            r = pmap[(y + nyi + nyy) * XRes + x + nxi + nxx];
                            if (r == 0)
                                r = sim.Photons[(y + nyi + nyy) * XRes + x + nxi + nxx];
                            if (r != 0 && (elements[Typ(r)].Properties & Props.Solid) == 0) {
                                var coef = (parts[i].Temp - 273.15f) / 10.0f;
                                parts[Id(r)].Vx = Restrict(parts[Id(r)].Vx + nxi * coef, -MaxVelocity, MaxVelocity);
                                parts[Id(r)].Vy = Restrict(parts[Id(r)].Vy + nyi * coef, -MaxVelocity, MaxVelocity);
                            }
                        }
                    }
                }
            }
        }
        return false;
    }
}
