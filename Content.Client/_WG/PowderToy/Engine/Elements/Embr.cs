// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/EMBR.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Embr
{
    public static PowderElement Define() => new()
    {
        Name = "EMBR",
        Colour = 0xFFF288,
        MenuVisible = false,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.4f,
        AirDrag = 0.001f * Cfds,
        AirLoss = 0.99f,
        Loss = 0.90f,
        Collision = 0.0f,
        Gravity = 0.07f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 21,
        Weight = 30,
        HeatConduct = 29,
        Properties = Props.Powder | Props.LifeDec | Props.LifeKill | Props.SparkSettle,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = 500.0f + 273.15f,
            Life = 50,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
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
                    if ((elements[Typ(r)].Properties & (Props.Solid | Props.Powder | Props.Liquid)) != 0 && (elements[Typ(r)].Properties & Props.SparkSettle) == 0)
                    {
                        sim.KillPart(i);
                        return true;
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if ((cpart.Ctype & 0xFFFFFF) != 0)
        {
            int maxComponent;
            look.Red = (cpart.Ctype & 0xFF0000) >> 16;
            look.Green = (cpart.Ctype & 0x00FF00) >> 8;
            look.Blue = cpart.Ctype & 0x0000FF;
            maxComponent = look.Red;

            if (look.Green > maxComponent) maxComponent = look.Green;
            if (look.Blue > maxComponent) maxComponent = look.Blue;
            if (maxComponent < 60)//make sure it isn't too dark to see
            {
                float multiplier = 60.0f / maxComponent;
                look.Red = (int) (look.Red * multiplier);
                look.Green = (int) (look.Green * multiplier);
                look.Blue = (int) (look.Blue * multiplier);
            }
        }
        else if (cpart.Tmp != 0)
        {
            look.Red = look.Green = look.Blue = 255;
        }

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
            int a = (int) ((cpart.Dcolour >> 24) & 0xFF);
            look.Red = (int) (((uint) a * ((cpart.Dcolour >> 16) & 0xFF) + (uint) ((255 - a) * look.Red)) >> 8);
            look.Green = (int) (((uint) a * ((cpart.Dcolour >> 8) & 0xFF) + (uint) ((255 - a) * look.Green)) >> 8);
            look.Blue = (int) (((uint) a * (cpart.Dcolour & 0xFF) + (uint) ((255 - a) * look.Blue)) >> 8);
        }
        look.FireRed = look.Red;
        look.FireGreen = look.Green;
        look.FireBlue = look.Blue;
        if (cpart.Tmp == 1)
        {
            look.Mode = PixelMode.FireAdd | PixelMode.Blend | PixelMode.Glow;
            look.FireAlpha = (cpart.Life - 15) * 4;
            look.Alpha = (cpart.Life + 15) * 4;
        }
        else if (cpart.Tmp == 2)
        {
            look.Mode = PixelMode.Flat | PixelMode.FireAdd;
            look.FireAlpha = 255;
        }
        else
        {
            look.Mode = PixelMode.Spark | PixelMode.Add;
            if (cpart.Life < 64) look.Alpha = 4 * cpart.Life;
        }
    }
}
