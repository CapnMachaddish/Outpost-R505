// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/STOR.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Stor
{
    public static PowderElement Define() => new()
    {
        Name = "STOR",
        Colour = 0x50DFDF,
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
        HeatConduct = 0,
        Properties = Props.Solid | Props.NoCtypeDraw,
        CarriesTypeIn = (1U << FieldCtype) | (1U << FieldTmp),
        Update = Update,
        Graphics = Graphics,
        CtypeDraw = CtypeDraw,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        if (!sim.IsElementOrNone(parts[i].Tmp))
            parts[i].Tmp = 0;
        if (parts[i].Life != 0 && parts[i].Tmp == 0)
            parts[i].Life--;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (parts[i].Tmp == 0 && parts[i].Life == 0 && Typ(r) != Pt.STOR && (elements[Typ(r)].Properties & Props.Solid) == 0 && (parts[i].Ctype == 0 || Typ(r) == parts[i].Ctype))
                    {
                        if (Typ(r) == Pt.SOAP)
                            Soap.Detach(sim, Id(r));
                        parts[i].Tmp = parts[Id(r)].Type;
                        parts[i].Temp = parts[Id(r)].Temp;
                        parts[i].Tmp2 = parts[Id(r)].Life;
                        parts[i].Tmp3 = parts[Id(r)].Tmp;
                        parts[i].Tmp4 = parts[Id(r)].Ctype;
                        sim.KillPart(Id(r));
                    }
                    if (parts[i].Tmp != 0 && Typ(r) == Pt.SPRK && parts[Id(r)].Ctype == Pt.PSCN && parts[Id(r)].Life > 0 && parts[Id(r)].Life < 4)
                    {
                        for (var ry1 = 1; ry1 >= -1; ry1--)
                        {
                            for (var rx1 = 0; rx1 >= -1 && rx1 <= 1; rx1 = -rx1 - rx1 + 1) // Oscillate the X starting at 0, 1, -1, 3, -5, etc (Though stop at -1)
                            {
                                var np = sim.CreatePart(-1, x + rx1, y + ry1, Typ(parts[i].Tmp));
                                if (np != -1)
                                {
                                    parts[np].Temp = parts[i].Temp;
                                    parts[np].Life = parts[i].Tmp2;
                                    parts[np].Tmp = parts[i].Tmp3;
                                    parts[np].Ctype = parts[i].Tmp4;
                                    parts[i].Tmp = 0;
                                    parts[i].Life = 10;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Tmp != 0) {
            look.Mode |= PixelMode.Glow;
            look.Red = 0x50;
            look.Green = 0xDF;
            look.Blue = 0xDF;
        } else {
            look.Red = 0x20;
            look.Green = 0xAF;
            look.Blue = 0xAF;
        }
    }

    public static bool CtypeDraw(PowderSimulation sim, int i, int t, int v)
    {
        var elements = sim.Elements;
        if ((elements[t].Properties & Props.Solid) != 0)
        {
            return false;
        }
        return PowderElements.BasicCtypeDraw(sim, i, t, v);
    }
}
