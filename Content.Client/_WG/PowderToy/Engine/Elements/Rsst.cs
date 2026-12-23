// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/RSST.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Rsst
{
    public static PowderElement Define() => new()
    {
        Name = "RSST",
        Colour = 0xF95B49,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.3f,
        AirDrag = 0.02f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.80f,
        Collision = 0.0f,
        Gravity = 0.15f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Hardness = 50,
        Weight = 33,
        HeatConduct = 55,
        Properties = Props.Liquid | Props.Conducts | Props.LifeDec | Props.NeutronPass | Props.PhotonPass,
        CarriesTypeIn = (1U << FieldCtype) | (1U << FieldTmp),
        Update = Update,
        Default =
        {
            Temp = RoomTemp + 20.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        for (int rx = -1; rx < 2; rx++)
        {
            for (int ry = -1; ry < 2; ry++)
            {
                var r = pmap[(y + ry) * XRes + x + rx];

                if (r == 0)
                    continue;

                //@ RSST + GUNP -> FIRW
                if (Typ(r) == Pt.GUNP)
                {
                    sim.CreatePart(i, x, y, Pt.FIRW);
                    sim.KillPart(Id(r));
                    return true;
                }

                //@ RSST + BCOL -> FSEP
                if (Typ(r) == Pt.BCOL)
                {
                    sim.CreatePart(i, x, y, Pt.FSEP);
                    parts[i].Life = 50;
                    sim.KillPart(Id(r));
                    return true;
                }

                // Set RSST ctype from nearby clone
                if (Typ(r) == Pt.CLNE || Typ(r) == Pt.PCLN)
                {
                    if (parts[Id(r)].Ctype != Pt.RSST)
                        parts[i].Ctype = parts[Id(r)].Ctype;
                }

                // Set RSST tmp from nearby breakable clone
                if (Typ(r) == Pt.BCLN || Typ(r) == Pt.PBCN)
                {
                    if (parts[Id(r)].Ctype != Pt.RSST)
                        parts[i].Tmp = parts[Id(r)].Ctype;
                }
            }
        }

        return false;
    }
}
