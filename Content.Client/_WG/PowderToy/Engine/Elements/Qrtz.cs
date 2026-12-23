// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/QRTZ.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Qrtz
{
    public static PowderElement Define() => new()
    {
        Name = "QRTZ",
        Colour = 0xAADDDD,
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
        Hardness = 0,
        Weight = 100,
        HeatConduct = 3,
        Properties = Props.Solid | Props.PhotonPass | Props.HotGlow | Props.LifeDec,
        HighTemperature = 2573.15f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Qrtz.Update,
        Graphics = Qrtz.Graphics,
        Create = Create,
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        int t = parts[i].Type;
        if (t == Pt.QRTZ)
        {
            var press = (int) (sim.Air.Pressure[y / Cell * XCells + x / Cell] * 64);
            var diffTolerance = parts[i].Temp * 1.0666f;
            if (press - parts[i].Tmp3 > diffTolerance || press - parts[i].Tmp3 < -diffTolerance)
            {
                //@ QRTZ -> PQRT
                sim.PartChangeType(i, x, y, Pt.PQRT);
                parts[i].Life = 5; //timer before it can grow or diffuse again
            }
            parts[i].Tmp3 = press;
        }
        if (parts[i].Life > 5)
            parts[i].Life = 5;
        // absorb SLTW
        if (parts[i].Tmp != -1)
        {
            for (var rx = -1; rx <= 1; rx++)
            {
                for (var ry = -1; ry <= 1; ry++)
                {
                    if (rx != 0 || ry != 0)
                    {
                        var r = pmap[(y + ry) * XRes + x + rx];
                        if (r == 0)
                            continue;
                        else if (Typ(r) == Pt.SLTW && sim.Random.Chance(1, 500))
                        {
                            sim.KillPart(Id(r));
                            parts[i].Tmp++;
                        }
                    }
                }
            }
        }
        // grow and diffuse
        if (parts[i].Tmp > 0 && (parts[i].Vx * parts[i].Vx + parts[i].Vy * parts[i].Vy) < 0.2f && parts[i].Life <= 0)
        {
            bool stopgrow = false;
            for (var trade = 0; trade < 9; trade++)
            {
                var rnd = sim.Random.Gen() % 0x3FF;
                var rx = (rnd % 5) - 2;
                var srx = (rnd % 3) - 1;
                rnd >>= 3;
                var ry = (rnd % 5) - 2;
                var sry = (rnd % 3) - 1;
                if (rx != 0 || ry != 0)
                {
                    if (!stopgrow)//try to grow
                    {
                        if (pmap[((uint) y + sry) * XRes + (uint) x + srx] == 0 && parts[i].Tmp != 0)
                        {
                            //@ PQRT/QRTZ -> 2xQRTZ
                            var np = sim.CreatePart(-1, (int) ((uint) x + srx), (int) ((uint) y + sry), Pt.QRTZ);
                            if (np > -1)
                            {
                                parts[np].Temp = parts[i].Temp;
                                parts[np].Tmp2 = parts[i].Tmp2;
                                if (sim.Random.Chance(1, 2))
                                {
                                    parts[np].Tmp2 = Clamp(parts[np].Tmp2 + sim.Random.Between(-1, 1), 0, 10);
                                }
                                parts[i].Tmp--;
                                if (t == Pt.PQRT)
                                {
                                    // If PQRT is stationary and has started growing particles of QRTZ, the PQRT is basically part of a new QRTZ crystal. So turn it back into QRTZ so that it behaves more like part of the crystal.
                                    sim.PartChangeType(i, x, y, Pt.QRTZ);
                                }
                                if (sim.Random.Chance(1, 2))
                                {
                                    parts[np].Tmp = -1;//dead qrtz
                                }
                                else if (parts[i].Tmp == 0 && sim.Random.Chance(1, 15))
                                {
                                    parts[i].Tmp = -1;
                                }
                                stopgrow = true;
                            }
                        }
                    }
                    //diffusion
                    var r = pmap[((uint) y + ry) * XRes + (uint) x + rx];
                    if (r == 0)
                        continue;
                    else if (Typ(r) == Pt.QRTZ && parts[i].Tmp > parts[Id(r)].Tmp && parts[Id(r)].Tmp >= 0)
                    {
                        var tmp = parts[i].Tmp - parts[Id(r)].Tmp;
                        if (tmp == 1)
                        {
                            parts[Id(r)].Tmp++;
                            parts[i].Tmp--;
                            break;
                        }
                        if (tmp > 0)
                        {
                            parts[Id(r)].Tmp += tmp / 2;
                            parts[i].Tmp -= tmp / 2;
                            break;
                        }
                    }
                }
            }
        }
        return false;
    }

    //QRTZ and PQRT
    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int z = (cpart.Tmp2 - 5) * 16;//speckles!
        look.Red += z;
        look.Green += z;
        look.Blue += z;
    }

    public static void Create(PowderSimulation sim, int i, int x, int y, int t, int v)
    {
        sim.Parts[i].Tmp2 = sim.Random.Between(0, 10);
        sim.Parts[i].Tmp3 = (int) (sim.Air.Pressure[y / Cell * XCells + x / Cell] * 64);
    }
}
