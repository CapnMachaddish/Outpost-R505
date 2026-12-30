// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/STKM2.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Stkm2
{
    public static PowderElement Define() => new()
    {
        Name = "STK2",
        Colour = 0x6464FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.5f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.2f,
        Loss = 1.0f,
        Collision = 0.0f,
        Gravity = 0.0f,
        NewtonianGravity = 0.0f,
        Diffusion = 0.0f,
        HotAir = 0.00f * Cfds,
        Hardness = 0,
        Weight = 50,
        HeatConduct = 0,
        Properties = Props.Energy | Props.NoCtypeDraw,
        CarriesTypeIn = 1U << FieldCtype,
        HighTemperature = 620.0f,
        HighTemperatureTransition = Pt.FIRE,
        Update = Update,
        Graphics = Stkm.Graphics,
        CreateAllowed = CreateAllowed,
        ChangeType = ChangeType,
        Default =
        {
            Temp = RoomTemp + 14.6f + 273.15f,
            Life = 100,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        return Stkm.RunStickman(sim.Player2, sim, i, x, y, surroundSpace, nt);
    }

    public static bool CreateAllowed(PowderSimulation sim, int i, int x, int y, int t)
    {
        return sim.ElementTotals[Pt.STKM2] <= 0 && !sim.Player2.Spwn;
    }

    public static void ChangeType(PowderSimulation sim, int i, int x, int y, int from, int to)
    {
        if (to == Pt.STKM2)
        {
            Stkm.InitLegs(sim, sim.Player2, i);
            sim.Player2.Spwn = true;
        }
        else
            sim.Player2.Spwn = false;
    }
}
