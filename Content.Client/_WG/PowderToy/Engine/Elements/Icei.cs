// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/ICEI.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Icei
{
    public static PowderElement Define() => new()
    {
        Name = "ICE",
        Colour = 0xA0C0FF,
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
        HotAir = -0.0003f * Cfds,
        Hardness = 20,
        Weight = 100,
        HeatConduct = 46,
        Properties = Props.Solid | Props.LifeDec | Props.NeutronPass,
        CarriesTypeIn = 1U << FieldCtype,
        HighPressure = 0.8f,
        HighPressureTransition = Pt.SNOW,
        HighTemperature = 252.05f,
        HighTemperatureTransition = SpecialTransition,
        Update = Update,
        Default =
        {
            Temp = RoomTemp - 50.0f + 273.15f,
            Ctype = Pt.WATR,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        if (parts[i].Ctype == Pt.FRZW)//get colder if it is from FRZW
        {
            parts[i].Temp = Restrict(parts[i].Temp - 1.0f, MinTemp, MaxTemp);
        }
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) == Pt.SALT || Typ(r) == Pt.SLTW)
                    {
                        if (parts[i].Temp > elements[Pt.SLTW].LowTemperature && sim.Random.Chance(1, 200))
                        {
                            //@ ICEI + SALT/SLTW -> 2xSLTW
                            sim.PartChangeType(i, x, y, Pt.SLTW);
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SLTW);
                            return false;
                        }
                    }
                    else if (Typ(r) == Pt.FRZZ && sim.Random.Chance(1, 200))
                    {
                        //@ ICEI + FRZZ -> ICEI + ICEI(FRZW)
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.ICEI);
                        parts[Id(r)].Ctype = Pt.FRZW;
                    }
                }
            }
        }
        return false;
    }
}
