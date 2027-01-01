// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/DMG.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Dmg
{
    public static PowderElement Define() => new()
    {
        Name = "DMG",
        Colour = 0x88FF88,
        MenuVisible = true,
        MenuSection = PowderMenu.Force,
        Enabled = true,
        Advection = 0.0f,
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

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int rad = 25;
        for (var rx = -1; rx <= 1; rx++)
        {
            for (var ry = -1; ry <= 1; ry++)
            {
                if (rx != 0 || ry != 0)
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                    if (Typ(r) != Pt.DMG && Typ(r) != Pt.EMBR && Typ(r) != Pt.DMND && Typ(r) != Pt.CLNE && Typ(r) != Pt.PCLN && Typ(r) != Pt.BCLN)
                    {
                        sim.KillPart(i);
                        for (var nxj = -rad; nxj <= rad; nxj++)
                        {
                            for (var nxi = -rad; nxi <= rad; nxi++)
                            {
                                if (x + nxi >= 0 && y + nxj >= 0 && x + nxi < XRes && y + nxj < YRes && (nxi != 0 || nxj != 0))
                                {
                                    var dist = (int) Math.Sqrt(Math.Pow(nxi, 2.0f) + Math.Pow(nxj, 2.0f));//;(pow((float)nxi,2))/(pow((float)rad,2))+(pow((float)nxj,2))/(pow((float)rad,2));
                                    if (dist == 0 || dist <= rad)
                                    {
                                        var rr = pmap[(y + nxj) * XRes + x + nxi];
                                        if (rr != 0)
                                        {
                                            var angle = Math.Atan2((float) nxj, nxi);
                                            var fx = Math.Cos(angle) * 7.0f;
                                            var fy = Math.Sin(angle) * 7.0f;
                                            parts[Id(rr)].Vx = (float) (parts[Id(rr)].Vx + fx);
                                            parts[Id(rr)].Vy = (float) (parts[Id(rr)].Vy + fy);
                                            sim.Air.Vx[(y + nxj) / Cell * XCells + (x + nxi) / Cell] = (float) (sim.Air.Vx[(y + nxj) / Cell * XCells + (x + nxi) / Cell] + fx);
                                            sim.Air.Vy[(y + nxj) / Cell * XCells + (x + nxi) / Cell] = (float) (sim.Air.Vy[(y + nxj) / Cell * XCells + (x + nxi) / Cell] + fy);
                                            sim.Air.Pressure[(y + nxj) / Cell * XCells + (x + nxi) / Cell] += 1.0f;
                                            var t = Typ(rr);
                                            if (t != 0 && elements[t].HighPressureTransition > -1 && elements[t].HighPressureTransition < ElementCount)
                                                sim.PartChangeType(Id(rr), x + nxi, y + nxj, elements[t].HighPressureTransition);
                                            else if (t == Pt.BMTL) //@ DMG + BMTL -> BRMT
                                                sim.PartChangeType(Id(rr), x + nxi, y + nxj, Pt.BRMT);
                                            else if (t == Pt.GLAS) //@ DMG + GLAS -> BGLA
                                                sim.PartChangeType(Id(rr), x + nxi, y + nxj, Pt.BGLA);
                                            else if (t == Pt.COAL) //@ DMG + COAL -> BCOL
                                                sim.PartChangeType(Id(rr), x + nxi, y + nxj, Pt.BCOL);
                                            else if (t == Pt.QRTZ) //@ DMG + QRTZ -> PQRT
                                                sim.PartChangeType(Id(rr), x + nxi, y + nxj, Pt.PQRT);
                                            else if (t == Pt.TUNG) //@ DMG + TUNG -> BRMT(TUNG)
                                            {
                                                sim.PartChangeType(Id(rr), x + nxi, y + nxj, Pt.BRMT);
                                                parts[Id(rr)].Ctype = Pt.TUNG;
                                            }
                                            else if (t == Pt.WOOD) //@ DMG + WOOD -> SAWD
                                                sim.PartChangeType(Id(rr), x + nxi, y + nxj, Pt.SAWD);
                                        }
                                    }
                                }
                            }
                        }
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
