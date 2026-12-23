// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/WIRE.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Wire
{
    public static PowderElement Define() => new()
    {
        Name = "WWLD",
        Colour = 0xFFCC00,
        MenuVisible = true,
        MenuSection = PowderMenu.Elec,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.00f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 250,
        Properties = Props.Solid,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int count = 0;
        /*
        0: wire
        1: spark head
        2: spark tail

        tmp is previous state, ctype is current state
        */
        //parts[i].tmp=parts[i].ctype;
        parts[i].Ctype = 0;
        if (parts[i].Tmp == 1)
        {
            parts[i].Ctype = 2;
        }
        else if (parts[i].Tmp == 2)
        {
            parts[i].Ctype = 0;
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
                    if (Typ(r) == Pt.SPRK && parts[Id(r)].Life == 3 && parts[Id(r)].Ctype == Pt.PSCN)
                    {
                        parts[i].Ctype = 1;
                        return false;
                    }
                    else if (Typ(r) == Pt.NSCN && parts[i].Tmp == 1)
                        sim.CreatePart(-1, x + rx, y + ry, Pt.SPRK);
                    else if (Typ(r) == Pt.WIRE && parts[Id(r)].Tmp == 1 && parts[i].Tmp == 0)
                        count++;
                }
            }
        }
        if (count == 1 || count == 2)
            parts[i].Ctype = 1;
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Ctype == 0)
        {
            look.Red = 255;
            look.Green = 204;
            look.Blue = 0;
            return;
        }
        if (cpart.Ctype == 1)
        {
            look.Red = 50;
            look.Green = 100;
            look.Blue = 255;
            //*pixel_mode |= PMODE_GLOW;
            return;
        }
        if (cpart.Ctype == 2)
        {
            look.Red = 255;
            look.Green = 100;
            look.Blue = 50;
            //*pixel_mode |= PMODE_GLOW;
            return;
        }
    }
}
