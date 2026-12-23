// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/GOLD.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Gold
{
    public static PowderElement Define() => new()
    {
        Name = "GOLD",
        Colour = 0xDCAD2C,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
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
        Hardness = 0,
        PhotonReflectWavelengths = 0x3C038100,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.Conducts | Props.HotGlow | Props.LifeDec | Props.NeutronPass,
        HighTemperature = 1337.0f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Update,
        Graphics = Graphics,
    };

    private static readonly int[] CheckCoordsY = { 0, 0, -4, 4 };

    private static readonly int[] CheckCoordsX = { -4, 4, 0, 0 };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        //Find nearby rusted iron (BMTL with tmp 1+)
        for (int j = 0; j < 8; j++)
        {
            var rndstore = sim.Random.Gen();
            var rx = (rndstore % 9) - 4;
            rndstore >>= 4;
            var ry = (rndstore % 9) - 4;
            if ((rx == 0) != (ry == 0)) {
                var r = pmap[((uint) y + ry) * XRes + (uint) x + rx];
                if (r == 0) continue;
                if (Typ(r) == Pt.BMTL && parts[Id(r)].Tmp != 0)
                {
                    //@ GOLD + BMTL -> GOLD + IRON
                    parts[Id(r)].Tmp = 0;
                    sim.PartChangeType(Id(r), (int) ((uint) x + rx), (int) ((uint) y + ry), Pt.IRON);
                }
            }
        }
        //Find sparks
        if (parts[i].Life == 0)
        {
            for (int j = 0; j < 4; j++)
            {
                var rx = CheckCoordsX[j];
                var ry = CheckCoordsY[j];
                var r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0) continue;
                if (Typ(r) == Pt.SPRK && parts[Id(r)].Life != 0 && parts[Id(r)].Life < 4)
                {
                    sim.PartChangeType(i, x, y, Pt.SPRK);
                    parts[i].Life = 4;
                    parts[i].Ctype = Pt.GOLD;
                }
            }
        }
        if (Typ(sim.Photons[y * XRes + x]) == Pt.NEUT)
        {
            if (sim.Random.Chance(1, 7))
            {
                sim.KillPart(Id(sim.Photons[y * XRes + x]));
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int rndstore = (int) ren.Random.Gen();
        look.Red += (rndstore % 10) - 5;
        rndstore >>= 4;
        look.Green += (rndstore % 10) - 5;
        rndstore >>= 4;
        look.Blue += (rndstore % 10) - 5;
    }
}
