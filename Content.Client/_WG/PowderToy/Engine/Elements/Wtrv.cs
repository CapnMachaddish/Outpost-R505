// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/WTRV.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Wtrv
{
    public static PowderElement Define() => new()
    {
        Name = "WTRV",
        Colour = 0xA0A0FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 1.0f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.30f,
        Collision = -0.1f,
        Gravity = -0.1f,
        Diffusion = 0.75f,
        HotAir = 0.0003f * Cfds,
        Hardness = 4,
        Weight = 1,
        HeatConduct = 48,
        Properties = Props.Gas,
        CarriesTypeIn = 1U << FieldCtype,
        LowTemperature = 371.0f,
        LowTemperatureTransition = SpecialTransition,
        Update = Update,
        Default =
        {
            Temp = RoomTemp + 100.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if ((Typ(r) == Pt.RBDM || Typ(r) == Pt.LRBD) && !sim.Legacy && parts[i].Temp > (273.15f + 12.0f) && sim.Random.Chance(1, 100))
                    {
                        //@ WTRV + RBDM/LRBD -> FIRE + RBDM/LRBD
                        sim.PartChangeType(i, x, y, Pt.FIRE);
                        parts[i].Life = 4;
                        parts[i].Ctype = Pt.WATR;
                    }
                }
            }
        }
        if (parts[i].Temp > 1273 && parts[i].Ctype == Pt.FIRE)
            parts[i].Temp -= parts[i].Temp / 1000;
        return false;
    }
}
