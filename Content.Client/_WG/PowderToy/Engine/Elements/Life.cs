// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LIFE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderTables;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Life
{
    public static PowderElement Define() => new()
    {
        Name = "LIFE",
        Colour = 0x0CAC00,
        MenuVisible = false,
        MenuSection = PowderMenu.Life,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 40,
        Properties = Props.Solid | Props.Life,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Temp = 9000.0f,
        },
    };

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        var colour1 = Rgb.Unpack(cpart.Dcolour);
        var colour2 = Rgb.Unpack((uint) cpart.Tmp);
        if (cpart.Dcolour == 0)
        {
            colour1 = 0xFFFFFF;
        }
        var ruleset = cpart.Ctype;
        bool renderDeco = ren.Decorations != DecorationLevel.AntiClickbait;
        if (ruleset >= 0 && ruleset < GolCount)
        {
            if (!renderDeco || ren.Decorations == DecorationLevel.Disabled)
            {
                colour1 = GolRules[ruleset].Colour;
                colour2 = GolRules[ruleset].Colour2;
                renderDeco = true;
            }
            ruleset = GolRules[ruleset].Rule;
        }
        if (renderDeco)
        {
            var states = ((ruleset >> 17) & 0xF) + 2;
            if (states == 2)
            {
                look.Red = colour1.Red;
                look.Green = colour1.Green;
                look.Blue = colour1.Blue;
            }
            else
            {
                var mul = (cpart.Tmp2 - 1) / (float) (states - 2);
                look.Red = (int) (colour1.Red * mul + colour2.Red * (1.0f - mul));
                look.Green = (int) (colour1.Green * mul + colour2.Green * (1.0f - mul));
                look.Blue = (int) (colour1.Blue * mul + colour2.Blue * (1.0f - mul));
            }
        }
        look.Mode |= PixelMode.NoDecoration;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        if (v == -1)
            v = 0;
        v &= 0x1FFFFF;
        sim.Parts[i].Ctype = v;
        if (v < GolCount)
        {
            sim.Parts[i].Dcolour = GolRules[v].Colour;
            sim.Parts[i].Tmp = (int) GolRules[v].Colour2;
            v = GolRules[v].Rule;
        }
        sim.Parts[i].Tmp2 = ((v >> 17) & 0xF) + 1;
    }
}
