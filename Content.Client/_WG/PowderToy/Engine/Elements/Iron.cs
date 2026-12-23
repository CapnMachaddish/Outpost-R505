// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/IRON.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Iron
{
    public static PowderElement Define() => new()
    {
        Name = "IRON",
        Colour = 0x707070,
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
        Meltable = 1,
        Hardness = 49,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.Conducts | Props.LifeDec | Props.HotGlow,
        HighTemperature = 1687.0f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Update,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        if (parts[i].Life != 0)
            return false;
        bool TryBreak()
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        switch (Typ(r))
                        {
                        case Pt.SALT:
                            //@ IRON + SALT -> BMTL + SALT
                            if (sim.Random.Chance(1, 47))
                                return true;
                            break;
                        case Pt.SLTW:
                            //@ IRON + SLTW -> BMTL + SLTW
                            if (sim.Random.Chance(1, 67))
                                return true;
                            break;
                        case Pt.WATR:
                            //@ IRON + WATR -> BMTL + WATR
                            if (sim.Random.Chance(1, 1200))
                                return true;
                            break;
                        case Pt.O2:
                            //@ IRON + O2 -> BMTL + O2
                            if (sim.Random.Chance(1, 250))
                                return true;
                            break;
                        case Pt.LO2:
                            //@ IRON + LO2 -> BMTL + LO2
                            return true;
                        default:
                            break;
                        }
                    }
                }
            }
            return false;
        }
        if (TryBreak())
        {
            sim.PartChangeType(i, x, y, Pt.BMTL);
            parts[i].Tmp = sim.Random.Between(20, 29);
        }
        return false;
    }
}
