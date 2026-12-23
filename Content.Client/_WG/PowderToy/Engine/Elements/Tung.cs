// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/TUNG.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Tung
{
    public static PowderElement Define() => new()
    {
        Name = "TUNG",
        Colour = 0x505050,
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
        Meltable = 1,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.Conducts | Props.LifeDec,
        HighTemperature = 3695.0f,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        bool splode = false;
        float MeltingPoint = elements[Pt.TUNG].HighTemperature;

        if (parts[i].Temp > 2400.0)
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (Typ(r) == Pt.O2)
                        {
                            splode = true;
                        }
                    }
                }
            }
        }
        if ((parts[i].Temp > MeltingPoint && sim.Random.Chance(1, 20)) || splode)
        {
            if (sim.Random.Chance(1, 50))
            {
                sim.Air.Pressure[y / Cell * XCells + x / Cell] += 50.0f;
            }
            else if (sim.Random.Chance(1, 100))
            {
                //@ TUNG -> FIRE
                sim.PartChangeType(i, x, y, Pt.FIRE);
                parts[i].Life = sim.Random.Between(0, 499);
                return true;
            }
            else
            {
                //@ TUNG -> LAVA(TUNG)
                sim.PartChangeType(i, x, y, Pt.LAVA);
                parts[i].Ctype = Pt.TUNG;
                return true;
            }
            if (splode)
            {
                parts[i].Temp = Restrict(MeltingPoint + sim.Random.Between(200, 799), MinTemp, MaxTemp);
            }
            parts[i].Vx += sim.Random.Between(-50, 50);
            parts[i].Vy += sim.Random.Between(-50, 50);
            return true;
        }
        var press = (int) (sim.Air.Pressure[y / Cell * XCells + x / Cell] * 64);
        var diff = press - parts[i].Tmp3;
        if (diff > 32 || diff < -32)
        {
            //@ TUNG -> BRMT(TUNG)
            sim.PartChangeType(i, x, y, Pt.BRMT);
            parts[i].Ctype = Pt.TUNG;
            return true;
        }
        parts[i].Tmp3 = press;
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        var elements = ren.Sim.Elements;
        float MeltingPoint = elements[Pt.TUNG].HighTemperature;
        double startTemp = MeltingPoint - 1500.0;
        double tempOver = (((cpart.Temp - startTemp) / 1500.0) * Math.PI) - (Math.PI / 2.0);
        if (tempOver > -(Math.PI / 2.0))
        {
            if (tempOver > Math.PI / 2.0)
                tempOver = Math.PI / 2.0;
            double gradv = Math.Sin(tempOver) + 1.0;
            look.FireRed = (int) (gradv * 258.0);
            look.FireGreen = (int) (gradv * 156.0);
            look.FireBlue = (int) (gradv * 112.0);
            look.FireAlpha = 30;

            look.Red += look.FireRed;
            look.Green += look.FireGreen;
            look.Blue += look.FireBlue;
            look.Mode |= PixelMode.FireAdd;
        }
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Tmp3 = (int) (sim.Air.Pressure[y / Cell * XCells + x / Cell] * 64);
    }
}
