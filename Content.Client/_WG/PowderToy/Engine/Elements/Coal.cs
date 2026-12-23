// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/COAL.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Coal
{
    public static PowderElement Define() => new()
    {
        Name = "COAL",
        Colour = 0x222222,
        MenuVisible = true,
        MenuSection = PowderMenu.Solids,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.0f,
        HotAir = 0.0f * Cfds,
        Hardness = 18,
        PhotonReflectWavelengths = 0x00000000,
        Weight = 100,
        HeatConduct = 200,
        Properties = Props.Solid,
        Update = Coal.Update,
        Graphics = Coal.Graphics,
        Default =
        {
            Life = 110,
            Tmp = 50,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        if (parts[i].Life <= 0) {
            sim.CreatePart(i, x, y, Pt.FIRE);
            return true;
        } else if (parts[i].Life < 100) {
            parts[i].Life--;
            sim.CreatePart(-1, x + sim.Random.Between(-1, 1), y + sim.Random.Between(-1, 1), Pt.FIRE);
        }
        if (parts[i].Type == Pt.COAL)
        {
            if (sim.Air.Pressure[y / Cell * XCells + x / Cell] > 4.3f && parts[i].Tmp > 40)
                parts[i].Tmp = 39;
            else if (parts[i].Tmp < 40 && parts[i].Tmp > 0)
                parts[i].Tmp--;
            else if (parts[i].Tmp <= 0) {
                //@ COAL -> BCOL
                sim.PartChangeType(i, x, y, Pt.BCOL);
                return true;
            }
        }
        if (parts[i].Temp > parts[i].Tmp2)
            parts[i].Tmp2 = (int) parts[i].Temp;
        return false;
    }

    private const float Frequency = MathF.PI / (2 * 300.0f - (300.0f - 200.0f));

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look) // Both COAL and Broken Coal
    {
        look.Red += (int) ((cpart.Tmp2 - 295.15f) / 3);

        if (look.Red > 170)
            look.Red = 170;
        if (look.Red < look.Green)
            look.Red = look.Green;

        look.Green = look.Blue = look.Red;

        // ((cpart->temp-295.15f) > 300.0f-200.0f)
        if (cpart.Temp > 395.15f)
        {
            //  q = ((cpart->temp-295.15f)>300.0f)?300.0f-(300.0f-200.0f):(cpart->temp-295.15f)-(300.0f-200.0f);
            var q = (int) ((cpart.Temp > 595.15f) ? 200.0f : cpart.Temp - 395.15f);

            look.Red += (int) (Math.Sin(Frequency * q) * 226);
            look.Green += (int) (-Math.Sin(Frequency * q * 4.55) * 34);
            look.Blue += (int) (-Math.Sin(Frequency * q * 2.22) * 64);
        }
    }
}
