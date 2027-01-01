// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GRAV.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Grav
{
    public static PowderElement Define() => new()
    {
        Name = "GRAV",
        Colour = 0x202020,
        MenuVisible = true,
        MenuSection = PowderMenu.Powders,
        Enabled = true,
        Advection = 0.7f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 1.00f,
        Loss = 1.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Flammable = 10,
        Hardness = 30,
        Weight = 85,
        HeatConduct = 70,
        Properties = Props.Powder | Props.LifeDec,
        Update = Update,
        Graphics = Graphics,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        if (parts[i].Vx * parts[i].Vx + parts[i].Vy * parts[i].Vy >= 0.1f && sim.Random.Chance(1, 512))
        {
            if (parts[i].Life == 0)
                parts[i].Life = 48;
        }

        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int GravR, GravB, GravG, GravR2, GravB2, GravG2;

        GravR = Abs((ren.Sim.CurrentTick % 120) - 60);
        GravG = Abs(((ren.Sim.CurrentTick + 60) % 120) - 60);
        GravB = Abs(((ren.Sim.CurrentTick + 120) % 120) - 60);
        GravR2 = Abs((ren.Sim.CurrentTick % 60) - 30);
        GravG2 = Abs(((ren.Sim.CurrentTick + 30) % 60) - 30);
        GravB2 = Abs(((ren.Sim.CurrentTick + 60) % 60) - 30);

        look.Red = 20;
        look.Green = 20;
        look.Blue = 20;
        if (cpart.Vx > 0)
        {
            look.Red += (int) (cpart.Vx * GravR);
            look.Green += (int) (cpart.Vx * GravG);
            look.Blue += (int) (cpart.Vx * GravB);
        }
        if (cpart.Vy > 0)
        {
            look.Red += (int) (cpart.Vy * GravG);
            look.Green += (int) (cpart.Vy * GravB);
            look.Blue += (int) (cpart.Vy * GravR);
        }
        if (cpart.Vx < 0)
        {
            look.Red -= (int) (cpart.Vx * GravB);
            look.Green -= (int) (cpart.Vx * GravR);
            look.Blue -= (int) (cpart.Vx * GravG);
        }
        if (cpart.Vy < 0)
        {
            look.Red -= (int) (cpart.Vy * GravR2);
            look.Green -= (int) (cpart.Vy * GravG2);
            look.Blue -= (int) (cpart.Vy * GravB2);
        }

        if (cpart.Life != 0)
        {
            look.Mode = PixelMode.FireAdd | PixelMode.Add | PixelMode.Glow | PixelMode.Flare;
            look.FireRed = Min(look.Red * 3, 255);
            look.FireGreen = Min(look.Green * 3, 255);
            look.FireBlue = Min(look.Blue * 3, 255);
            look.FireAlpha = (cpart.Life + 15) * 4;
            look.Alpha = (cpart.Life + 15) * 4;
        }
        else
            look.Mode = PixelMode.Add;

    }
}
