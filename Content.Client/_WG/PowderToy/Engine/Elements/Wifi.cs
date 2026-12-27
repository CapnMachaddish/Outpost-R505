// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/WIFI.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Wifi
{
    public static PowderElement Define() => new()
    {
        Name = "WIFI",
        Colour = 0x40A060,
        MenuVisible = true,
        MenuSection = PowderMenu.Elec,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 2,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid,
        HighPressure = 15.0f,
        HighPressureTransition = Pt.BRMT,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        parts[i].Tmp = (int) ((parts[i].Temp - 73.15f) / 100 + 1);
        if (parts[i].Tmp >= Channels) parts[i].Tmp = Channels - 1;
        else if (parts[i].Tmp < 0) parts[i].Tmp = 0;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    // wireless[][0] - whether channel is active on this frame
                    // wireless[][1] - whether channel should be active on next frame
                    if (sim.Wireless[parts[i].Tmp, 0] != 0)
                    {
                        if ((Typ(r) == Pt.NSCN || Typ(r) == Pt.PSCN || Typ(r) == Pt.INWR) && parts[Id(r)].Life == 0 && sim.Wireless[parts[i].Tmp, 0] != 0)
                        {
                            parts[Id(r)].Ctype = Typ(r);
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.SPRK);
                            parts[Id(r)].Life = 4;
                        }
                    }
                    if (Typ(r) == Pt.SPRK && parts[Id(r)].Ctype != Pt.NSCN && parts[Id(r)].Life >= 3)
                    {
                        sim.Wireless[parts[i].Tmp, 1] = 1;
                        sim.WirelessTimer = 2;
                    }
                }
            }
        }
        return false;
    }

    private const float Frequency = 0.0628f;

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int q = (int) ((cpart.Temp - 73.15f) / 100 + 1);
        look.Red = (int) (Math.Sin(Frequency * q + 0) * 127 + 128);
        look.Green = (int) (Math.Sin(Frequency * q + 2) * 127 + 128);
        look.Blue = (int) (Math.Sin(Frequency * q + 4) * 127 + 128);
        look.Mode |= PixelMode.DebugLines;
    }
}
