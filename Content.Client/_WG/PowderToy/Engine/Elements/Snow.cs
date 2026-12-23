// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/SNOW.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Snow
{
    public static PowderElement Define() => new()
    {
        Name = "SNOW",
        Colour = 0xC0E0FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = 0.7f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.90f,
        Collision = -0.1f,
        Gravity = 0.05f,
        Diffusion = 0.01f,
        HotAir = -0.00005f * Cfds,
        Falldown = 1,
        Hardness = 20,
        PhotonReflectWavelengths = 0x03FFFFFF,
        Weight = 50,
        HeatConduct = 46,
        Properties = Props.Powder | Props.NeutronPass,
        CarriesTypeIn = 1U << FieldCtype,
        HighTemperature = 252.05f,
        HighTemperatureTransition = SpecialTransition,
        Update = Update,
        Default =
        {
            Temp = RoomTemp - 30.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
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
                    //@ SNOW + SALT/SLTW -> 2xSLTW
                    if ((Typ(r) == Pt.SALT || Typ(r) == Pt.SLTW) && sim.Random.Chance(1, 333))
                    {
                        sim.PartChangeType(i, x, y, Pt.SLTW);
                        sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SLTW);
                    }
                }
            }
        }
        return false;
    }
}
