// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/RPEL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Rpel
{
    public static PowderElement Define() => new()
    {
        Name = "RPEL",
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
        HeatConduct = 0,
        Properties = Props.Solid,
        Update = Update,
        CtypeDraw = PowderElements.BasicCtypeDraw,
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
        int r, rx, ry, ri;
        for (ri = 0; ri <= 10; ri++)
        {
            rx = sim.Random.Between(-10, 10);
            ry = sim.Random.Between(-10, 10);
            if (x + rx >= 0 && x + rx < XRes && y + ry >= 0 && y + ry < YRes && (rx != 0 || ry != 0))
            {
                r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0)
                    r = sim.Photons[(y + ry) * XRes + x + rx];

                if (r != 0 && (elements[Typ(r)].Properties & Props.Solid) == 0) {
                    if (parts[i].Ctype == 0 || parts[i].Ctype == parts[Id(r)].Type) {
                        parts[Id(r)].Vx = Restrict((float) (parts[Id(r)].Vx + Sign(rx) * ((parts[i].Temp - 273.15) / 10.0f)), -MaxVelocity, MaxVelocity);
                        parts[Id(r)].Vy = Restrict((float) (parts[Id(r)].Vy + Sign(ry) * ((parts[i].Temp - 273.15) / 10.0f)), -MaxVelocity, MaxVelocity);
                    }
                }
            }
        }
        return false;
    }
}
