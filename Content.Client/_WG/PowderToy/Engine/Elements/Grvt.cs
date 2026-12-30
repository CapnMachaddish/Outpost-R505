// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GRVT.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Grvt
{
    public static PowderElement Define() => new()
    {
        Name = "GRVT",
        Colour = 0x00EE76,
        MenuVisible = true,
        MenuSection = PowderMenu.Nuclear,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 1.00f,
        Loss = 1.00f,
        Collision = -.99f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = -1,
        HeatConduct = 61,
        Properties = Props.Energy | Props.LifeDec | Props.LifeKillDec,
        Update = Update,
        Graphics = Graphics,
        Create = Create,
        Default =
        {
            Tmp = 7,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        //at higher tmps they just go completely insane
        if (parts[i].Tmp >= 100)
            parts[i].Tmp = 100;
        if (parts[i].Tmp <= -100)
            parts[i].Tmp = -100;

        int under = pmap[y * XRes + x];
        int utype = Typ(under);

        //Randomly kill GRVT inside RSSS
        if (utype == Pt.RSSS && sim.Random.Chance(1, 5))
        {
            sim.KillPart(i);
            return true;
        }
        sim.GravityMass[y / Cell * XCells + x / Cell] = 0.2f * parts[i].Tmp;
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.FireAlpha = 5;
        look.FireRed = 0;
        look.FireGreen = 250;
        look.FireBlue = 170;

        look.Mode |= PixelMode.FireBlend;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        float a = sim.Random.Between(0, 359) * MathF.PI / 180.0f;
        sim.Parts[i].Life = 250 + sim.Random.Between(0, 199);
        sim.Parts[i].Vx = 2.0f * Cos(a);
        sim.Parts[i].Vy = 2.0f * Sin(a);
    }
}
