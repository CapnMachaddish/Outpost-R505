// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LCRY.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Lcry
{
    public static PowderElement Define() => new()
    {
        Name = "LCRY",
        Colour = 0x505050,
        MenuVisible = true,
        MenuSection = PowderMenu.Powered,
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
        Properties = Props.Solid,
        HighTemperature = 1273.0f,
        HighTemperatureTransition = Pt.BGLA,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int check, setto;
        switch (parts[i].Tmp)
        {
        case 1:
            if (parts[i].Life <= 0)
                parts[i].Tmp = 0;
            else
            {
                parts[i].Life -= 2;
                if (parts[i].Life < 0)
                    parts[i].Life = 0;
                parts[i].Tmp2 = parts[i].Life;
            }
            goto case 0;
        case 0:
            check = 3;
            setto = 1;
            break;
        case 2:
            if (parts[i].Life >= 10)
                parts[i].Tmp = 3;
            else
            {
                parts[i].Life += 2;
                if (parts[i].Life > 10)
                    parts[i].Life = 10;
                parts[i].Tmp2 = parts[i].Life;
            }
            goto case 3;
        case 3:
            check = 0;
            setto = 2;
            break;
        default:
            parts[i].Tmp = 0;
            parts[i].Life = 0;
            return false;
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
                    if (Typ(r) == Pt.LCRY && parts[Id(r)].Tmp == check)
                    {
                        parts[Id(r)].Tmp = setto;
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        bool deco = false;
        if (ren.Decorations != DecorationLevel.Disabled && cpart.Dcolour != 0 && (cpart.Dcolour & 0xFF000000) != 0)
        {
            if (ren.Decorations == DecorationLevel.Enabled) // if blackDecorations is off, always show deco
                deco = true;
            else if (((cpart.Dcolour >> 24) & 0xFF) >= 250 && ((cpart.Dcolour >> 16) & 0xFF) <= 5 && ((cpart.Dcolour >> 8) & 0xFF) <= 5 && (cpart.Dcolour & 0xFF) <= 5) // else only render black deco
                deco = true;
        }

        if (deco)
        {
            look.Red = (int) ((cpart.Dcolour >> 16) & 0xFF);
            look.Green = (int) ((cpart.Dcolour >> 8) & 0xFF);
            look.Blue = (int) (cpart.Dcolour & 0xFF);

            if (cpart.Tmp2 < 10) {
                look.Red /= 10 - cpart.Tmp2;
                look.Green /= 10 - cpart.Tmp2;
                look.Blue /= 10 - cpart.Tmp2;
            }
        }
        else
        {
            look.Red = look.Green = look.Blue = 0x50 + ((cpart.Tmp2 > 10 ? 10 : cpart.Tmp2) * 10);
        }
        look.Mode |= PixelMode.NoDecoration;
    }
}
