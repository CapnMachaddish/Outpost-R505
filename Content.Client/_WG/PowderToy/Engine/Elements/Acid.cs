// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/ACID.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Acid
{
    public static PowderElement Define() => new()
    {
        Name = "ACID",
        Colour = 0xED55FF,
        MenuVisible = true,
        MenuSection = PowderMenu.Liquid,
        Enabled = true,
        Advection = 0.6f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 2,
        Flammable = 40,
        Hardness = 0,
        PhotonReflectWavelengths = 0x1FE001FE,
        Weight = 10,
        HeatConduct = 34,
        Properties = Props.Liquid | Props.Deadly,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Life = 75,
        },
    };

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        for (var rx = -2; rx <= 2; rx++)
        {
            for (var ry = -2; ry <= 2; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    int rt = Typ(r);
                    if (rt != Pt.ACID && rt != Pt.CAUS)
                    {
                        if (rt == Pt.PLEX || rt == Pt.NITR || rt == Pt.GUNP || rt == Pt.RBDM || rt == Pt.LRBD)
                        {
                            //@ ACID + PLEX/NITR/GUNP/RBDM/LRBD -> 2xFIRE
                            sim.PartChangeType(i, x, y, Pt.FIRE);
                            sim.PartChangeType(Id(r), x + rx, y + ry, Pt.FIRE);
                            parts[i].Life = 4;
                            parts[Id(r)].Life = 4;
                        }
                        else if (rt == Pt.WTRV)
                        {
                            if (sim.Random.Chance(1, 250))
                            {
                                //@ ACID + WTRV -> CAUS
                                sim.PartChangeType(i, x, y, Pt.CAUS);
                                parts[i].Life = sim.Random.Between(25, 74);
                                sim.KillPart(Id(r));
                            }
                        }
                        else if (rt != Pt.CLNE && rt != Pt.PCLN && ((rt != Pt.FOG && rt != Pt.RIME) || parts[Id(r)].Tmp <= 5) && parts[i].Life > 50 && sim.Random.Chance(elements[rt].Hardness, 1000))
                        {
                            if (sim.PartsAvg(i, Id(r), Pt.GLAS) != Pt.GLAS)//GLAS protects stuff from acid
                            {
                                float newtemp = (60.0f - (float) elements[rt].Hardness) * 7.0f;
                                if (newtemp < 0) {
                                    newtemp = 0;
                                }
                                parts[i].Temp += newtemp;
                                parts[i].Life--;
                                switch (rt)
                                {
                                case Pt.LITH:
                                    //@ ACID + LITH -> ACID + H2
                                    sim.PartChangeType(Id(r), x + rx, y + ry, Pt.H2);
                                    break;

                                default:
                                    sim.KillPart(Id(r));
                                    break;
                                }
                            }
                        }
                        else if (parts[i].Life <= 50)
                        {
                            sim.KillPart(i);
                            return true;
                        }
                    }
                }
            }
        }
        for (var trade = 0; trade < 2; trade++)
        {
            var rx = sim.Random.Between(-2, 2);
            var ry = sim.Random.Between(-2, 2);
            if (rx != 0 || ry != 0)
            {
                var r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0)
                    continue;
                if (Typ(r) == Pt.ACID && parts[i].Life > parts[Id(r)].Life && parts[i].Life > 0)//diffusion
                {
                    int temp = parts[i].Life - parts[Id(r)].Life;
                    if (temp == 1)
                    {
                        parts[Id(r)].Life++;
                        parts[i].Life--;
                    }
                    else if (temp > 0)
                    {
                        parts[Id(r)].Life += temp / 2;
                        parts[i].Life -= temp / 2;
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        int s = cpart.Life;
        if (s > 75) s = 75; //These two should not be here.
        if (s < 49) s = 49;
        s = (s - 49) * 3;
        if (s == 0) s = 1;
        look.Red += s * 4;
        look.Green += s * 1;
        look.Blue += s * 2;
        look.Mode |= PixelMode.Blur;
    }
}
