// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/FOG.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Fog
{
    public static PowderElement Define() => new()
    {
        Name = "FOG",
        Colour = 0xAAAAAA,
        MenuVisible = true,
        MenuSection = PowderMenu.Gas,
        Enabled = true,
        Advection = 0.8f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.4f,
        Loss = 0.70f,
        Collision = -0.1f,
        Gravity = 0.0f,
        Diffusion = 0.99f,
        HotAir = 0.000f * Cfds,
        Hardness = 30,
        Weight = 1,
        HeatConduct = 100,
        Properties = Props.Gas | Props.LifeDec,
        CarriesTypeIn = 1U << FieldCtype,
        HighTemperature = 373.15f,
        HighTemperatureTransition = Pt.WTRV,
        Update = Update,
        Default =
        {
            Temp = 243.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if ((elements[Typ(r)].Properties & Props.Solid) != 0 && sim.Random.Chance(1, 10) && parts[i].Life == 0 && !(Typ(r) == Pt.CLNE || Typ(r) == Pt.PCLN || Typ(r) == Pt.BCLN || Typ(r) == Pt.PBCN))
                    {
                        //@ FOG -> RIME
                        sim.PartChangeType(i, x, y, Pt.RIME);
                    }
                    if (Typ(r) == Pt.SPRK)
                    {
                        parts[i].Life += sim.Random.Between(0, 19);
                    }
                    // GAS increases acidity
                    if (Typ(r) == Pt.GAS && parts[i].Tmp < 10)
                    {
                        sim.KillPart(Id(r));
                        if (parts[i].Ctype == Pt.DSTW)
                            parts[i].Ctype = 0;
                        else
                            parts[i].Tmp++;
                    }
                }
            }
        }
        return false;
    }
}
