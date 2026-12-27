// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/BOMB.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Bomb
{
    public static PowderElement Define() => new()
    {
        Name = "BOMB",
        Colour = 0xFFF288,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.6f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.98f,
        Loss = 0.95f,
        Collision = 0.0f,
        Gravity = 0.1f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 20,
        Weight = 30,
        HeatConduct = 29,
        Properties = Props.Powder | Props.SparkSettle,
        Update = Update,
        Graphics = Graphics,
        Default =
        {
            Temp = RoomTemp - 2.0f + 273.15f,
        },
    };

    public static void Explode(PowderSimulation sim, int x, int y)
    {
        const int rad = 8;

        for (var nxj = -rad; nxj <= rad; nxj++)
        {
            for (var nxi = -rad; nxi <= rad; nxi++)
            {
                if ((nxi * nxi + nxj * nxj) <= rad * rad)
                {
                    int ynxj = y + nxj, xnxi = x + nxi;

                    if (!InBounds(xnxi, ynxj))
                        continue;

                    var r = sim.Map[ynxj * XRes + xnxi];
                    var nt = Typ(r);
                    if (nt != Pt.DMND && nt != Pt.CLNE && nt != Pt.PCLN && nt != Pt.BCLN && nt != Pt.VIBR)
                    {
                        if (nt != 0)
                            sim.KillPart(Id(r));
                        sim.Air.Pressure[ynxj / Cell * XCells + xnxi / Cell] += 0.1f;
                        //@ BOMB -> EMBR
                        var nb = sim.CreatePart(-3, xnxi, ynxj, Pt.EMBR);
                        if (nb != -1)
                        {
                            sim.Parts[nb].Tmp = 2;
                            sim.Parts[nb].Life = 2;
                            sim.Parts[nb].Temp = MaxTemp;
                        }
                    }
                }
            }
        }
        for (var nxj = -(rad + 1); nxj <= (rad + 1); nxj++)
        {
            for (var nxi = -(rad + 1); nxi <= (rad + 1); nxi++)
            {
                if ((nxi * nxi + nxj * nxj) <= (rad + 1) * (rad + 1))
                {
                    int ynxj = y + nxj, xnxi = x + nxi;

                    if (!InBounds(xnxi, ynxj))
                        continue;

                    if (Typ(sim.Map[ynxj * XRes + xnxi]) != 0)
                        continue;

                    //@ BOMB -> EMBR
                    var nb = sim.CreatePart(-3, xnxi, ynxj, Pt.EMBR);
                    if (nb != -1)
                    {
                        sim.Parts[nb].Tmp = 0;
                        sim.Parts[nb].Life = 50;
                        sim.Parts[nb].Temp = MaxTemp;
                        sim.Parts[nb].Vx = (float) sim.Random.Between(-20, 20);
                        sim.Parts[nb].Vy = (float) sim.Random.Between(-20, 20);
                    }
                }
            }
        }
    }

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var pmap = sim.Map;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    var rt = Typ(r);
                    if (rt != Pt.BOMB && rt != Pt.EMBR && rt != Pt.DMND && rt != Pt.CLNE && rt != Pt.PCLN && rt != Pt.BCLN && rt != Pt.VIBR)
                    {
                        sim.KillPart(i);
                        Bomb.Explode(sim, x, y);
                        return true;
                    }
                }
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.Mode |= PixelMode.Flare;
    }
}
