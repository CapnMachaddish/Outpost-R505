// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/C5.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class C5
{
    public static PowderElement Define() => new()
    {
        Name = "C-5",
        Colour = 0x2050E0,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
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
        HeatConduct = 88,
        Properties = Props.Solid | Props.NeutronPenetrate | Props.PhotonPass | Props.LifeDec,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if ((Typ(r) != Pt.C5 && parts[Id(r)].Temp < 100 && !sim.IsHeatInsulator(parts[Id(r)])) || Typ(r) == Pt.CFLM)
                    {
                        if (sim.Random.Chance(1, 6))
                        {
                            //@ C5 -> CFLM
                            sim.PartChangeType(i, x, y, Pt.CFLM);
                            parts[Id(r)].Temp = parts[i].Temp = 0;
                            parts[i].Life = sim.Random.Between(50, 199);
                            sim.Air.Pressure[y / Cell * XCells + x / Cell] = (float) (sim.Air.Pressure[y / Cell * XCells + x / Cell] + 1.5);
                        }
                    }
                }
            }
        }
        if (parts[i].Ctype != 0 && parts[i].Life == 0)
        {
            float vx = ((parts[i].Tmp << 16) >> 16) / 255.0f;
            float vy = (parts[i].Tmp >> 16) / 255.0f;
            float dx = ((parts[i].Tmp2 << 16) >> 16) / 255.0f;
            float dy = (parts[i].Tmp2 >> 16) / 255.0f;
            var r = sim.CreatePart(-3, x, y, Pt.PHOT);
            if (r != -1)
            {
                parts[r].Ctype = parts[i].Ctype;
                parts[r].X += dx;
                parts[r].Y += dy;
                parts[r].Vx = vx;
                parts[r].Vy = vy;
                parts[r].Temp = parts[i].Temp;
            }
            parts[i].Ctype = 0;
            parts[i].Tmp = 0;
            parts[i].Tmp2 = 0;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Ctype == 0)
            return;

        int x = 0;
        look.Red = look.Green = look.Blue = 0;
        for (x = 0; x < 12; x++) {
            look.Red += (cpart.Ctype >> (x + 18)) & 1;
            look.Blue += (cpart.Ctype >> x) & 1;
        }
        for (x = 0; x < 12; x++)
            look.Green += (cpart.Ctype >> (x + 9)) & 1;
        x = 624 / (look.Red + look.Green + look.Blue + 1);
        look.Red *= x;
        look.Green *= x;
        look.Blue *= x;

        look.FireAlpha = 100;
        look.FireRed = look.Red;
        look.FireGreen = look.Green;
        look.FireBlue = look.Blue;

        look.Mode &= ~PixelMode.Flat;
        look.Mode |= PixelMode.FireAdd | PixelMode.Add | PixelMode.NoDecoration;
    }
}
