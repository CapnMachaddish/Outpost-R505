// Ported from The Powder Toy (GPL-3.0), src/simulation/Element.cpp and SimulationData.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>What elements without behaviour of their own do. The elements are in Elements, a file each.</summary>
public static partial class PowderElements
{
    /// <summary>Draws liquids with blur, gases as faint fire and radioactive elements with a glow.</summary>
    public static void DefaultGraphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        var properties = ren.Sim.Elements[cpart.Type].Properties;
        if ((properties & Props.Radioactive) != 0)
            look.Mode |= PixelMode.Glow;

        if ((properties & Props.Liquid) != 0)
            look.Mode |= PixelMode.Blur;

        if ((properties & Props.Gas) == 0)
            return;

        look.Mode = look.Mode & ~PixelMode.All | PixelMode.FireBlend | PixelMode.DecorateFire;
        look.FireRed = look.Red / 2;
        look.FireGreen = look.Green / 2;
        look.FireBlue = look.Blue / 2;
        look.FireAlpha = 125;
    }

    /// <summary>Painting onto the element sets what it makes or lets through.</summary>
    public static bool BasicCtypeDraw(PowderSimulation sim, int i, int t, int v)
    {
        if (sim.Parts[i].Type == t || (sim.Elements[t].Properties & Props.NoCtypeDraw) != 0)
            return false;

        sim.Parts[i].Ctype = t;
        return true;
    }

    public static bool CtypeDrawVInTmp(PowderSimulation sim, int i, int t, int v)
    {
        if (!BasicCtypeDraw(sim, i, t, v))
            return false;

        if (t == Pt.LIFE)
            sim.Parts[i].Tmp = v;

        return true;
    }

    public static bool CtypeDrawVInCtype(PowderSimulation sim, int i, int t, int v)
    {
        if (!BasicCtypeDraw(sim, i, t, v))
            return false;

        if (t == Pt.LIFE)
            sim.Parts[i].Ctype |= MapId(v);

        return true;
    }
}
