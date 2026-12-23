// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/VRSS.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Vrss
{
    public static PowderElement Define() => new()
    {
        Name = "VRSS",
        Colour = 0xD408CD,
        MenuVisible = false,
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
        Hardness = 1,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.Deadly,
        CarriesTypeIn = 1U << FieldTmp2,
        HighTemperature = 305.0f,
        HighTemperatureTransition = Pt.VIRS,
        Update = Virs.Update,
        Graphics = Graphics,
        Default =
        {
            Temp = RoomTemp + 273.15f,
            Tmp4 = 250,
        },
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.Mode |= PixelMode.NoDecoration;
    }
}
