// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/URAN.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Uran
{
    public static PowderElement Define() => new()
    {
        Name = "URAN",
        Colour = 0x707020,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.4f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.4f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 0,
        PhotonReflectWavelengths = 0x003FC000,
        Weight = 90,
        HeatConduct = 251,
        Properties = Props.Powder | Props.Radioactive,
        Update = Update,
        Default =
        {
            Temp = RoomTemp + 30.0f + 273.15f,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        if (!sim.Legacy && sim.Air.Pressure[y / Cell * XCells + x / Cell] > 0.0f)
        {
            if (parts[i].Temp == MinTemp)
            {
                parts[i].Temp += .01f;
            }
            else
            {
                parts[i].Temp = Restrict((parts[i].Temp * (1 + (sim.Air.Pressure[y / Cell * XCells + x / Cell] / 2000))) + MinTemp, MinTemp, MaxTemp);
            }
        }
        return false;
    }
}
