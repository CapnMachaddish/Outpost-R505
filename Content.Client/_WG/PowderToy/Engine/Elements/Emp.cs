// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/EMP.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Emp
{
    public static PowderElement Define() => new()
    {
        Name = "EMP",
        Colour = 0x66AAFF,
        MenuVisible = true,
        MenuSection = PowderMenu.Elec,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.0f,
        HotAir = 0.0f * Cfds,
        Hardness = 3,
        Weight = 100,
        HeatConduct = 121,
        Properties = Props.Solid | Props.LifeDec,
        Graphics = Graphics,
    };

    public static void Heat(PowderSimulation sim, SmallBinomial chances, float step, ref Particle p)
    {
        p.Temp = Restrict(p.Temp + chances.Calc(sim.Random.Uniform01()) * step, MinTemp, MaxTemp);
    }

    public static void Trigger(PowderSimulation sim, int triggerCount)
    {
        /* Known differences from original one-particle-at-a-time version:
        * - SPRK that disappears during a frame (such as SPRK with life==0 on that frame) will not cause destruction around it.
        * - SPRK neighbour effects are calculated assuming the SPRK exists and causes destruction around it for the entire frame (so was not turned into BREL/NTCT partway through). This means mass EMP will be more destructive.
        * - The chance of a METL particle near sparked semiconductor turning into BRMT within 1 frame is different if triggerCount>2. See comment for prob_breakMETLMore.
        * - Probability of centre isElec particle breaking is slightly different (1/48 instead of 1-(1-1/80)*(1-1/120) = just under 1/48).
        */

        var parts = sim.Parts;

        float prob_changeCenter = BinomialGte1(triggerCount, 1.0f / 48);
        var temp_center = new SmallBinomial((uint) triggerCount, 1.0f / 100, 4);

        float prob_breakMETL = BinomialGte1(triggerCount, 1.0f / 300);
        float prob_breakBMTL = BinomialGte1(triggerCount, 1.0f / 160);
        var temp_metal = new SmallBinomial((uint) triggerCount, 1.0f / 280, 4);
        /* Probability of breaking from BMTL to BRMT, given that the particle has just broken from METL to BMTL. There is no mathematical reasoning for the numbers used, other than:
        * - larger triggerCount should make this more likely, so it should depend on triggerCount instead of being a constant probability
        * - triggerCount==1 should make this a chance of 0 (matching previous behaviour)
        * - triggerCount==2 should make this a chance of 1/160 (matching previous behaviour)
        */
        // TODO: work out in a more mathematical way what this should be?
        float prob_breakMETLMore = BinomialGte1(triggerCount / 2, 1.0f / 160);

        float prob_randWIFI = BinomialGte1(triggerCount, 1.0f / 8);
        float prob_breakWIFI = BinomialGte1(triggerCount, 1.0f / 16);

        float prob_breakSWCH = BinomialGte1(triggerCount, 1.0f / 100);
        var temp_SWCH = new SmallBinomial((uint) triggerCount, 1.0f / 100, 5);

        float prob_breakARAY = BinomialGte1(triggerCount, 1.0f / 60);

        float prob_randDLAY = BinomialGte1(triggerCount, 1.0f / 70);

        for (int r = 0; r < sim.Active; r++)
        {
            int t = parts[r].Type;
            var rx = (int) parts[r].X;
            var ry = (int) parts[r].Y;
            if (t == Pt.SPRK || (t == Pt.SWCH && parts[r].Life != 0 && parts[r].Life != 10) || (t == Pt.WIRE && parts[r].Ctype > 0))
            {
                bool is_elec = false;
                if (parts[r].Ctype == Pt.PSCN || parts[r].Ctype == Pt.NSCN || parts[r].Ctype == Pt.PTCT ||
                    parts[r].Ctype == Pt.NTCT || parts[r].Ctype == Pt.INST || parts[r].Ctype == Pt.SWCH || t == Pt.WIRE || t == Pt.SWCH)
                {
                    is_elec = true;
                    Heat(sim, temp_center, 3000.0f, ref parts[r]);
                    //@ EMP + PSCN/NSCN/PTCT/NTCT/INST/SWCH/WIRE -> EMP + BREC/NTCT
                    if (sim.Random.Uniform01() < prob_changeCenter)
                    {
                        if (sim.Random.Chance(2, 5))
                            sim.PartChangeType(r, rx, ry, Pt.BREC);
                        else
                            sim.PartChangeType(r, rx, ry, Pt.NTCT);
                    }
                }
                for (int nx = -2; nx <= 2; nx++)
                    for (int ny = -2; ny <= 2; ny++)
                        if (rx + nx >= 0 && ry + ny >= 0 && rx + nx < XRes && ry + ny < YRes && (rx != 0 || ry != 0))
                        {
                            int n = sim.Map[(ry + ny) * XRes + rx + nx];
                            if (n == 0)
                                continue;
                            int ntype = Typ(n);
                            n = Id(n);
                            //Some elements should only be affected by wire/swch, or by a spark on inst/semiconductor
                            //So not affected by spark on metl, watr etc
                            if (is_elec)
                            {
                                switch (ntype)
                                {
                                case Pt.METL:
                                    Heat(sim, temp_metal, 3000.0f, ref parts[n]);
                                    if (sim.Random.Uniform01() < prob_breakMETL)
                                    {
                                        //@ EMP + METL -> EMP + BMTL/BRMT
                                        sim.PartChangeType(n, rx + nx, ry + ny, Pt.BMTL);
                                        if (sim.Random.Uniform01() < prob_breakMETLMore)
                                        {
                                            sim.PartChangeType(n, rx + nx, ry + ny, Pt.BRMT);
                                            parts[n].Temp = Restrict(parts[n].Temp + 1000.0f, MinTemp, MaxTemp);
                                        }
                                    }
                                    break;
                                case Pt.BMTL:
                                    //@ EMP + BMTL -> EMP + BRMT
                                    Heat(sim, temp_metal, 3000.0f, ref parts[n]);
                                    if (sim.Random.Uniform01() < prob_breakBMTL)
                                    {
                                        sim.PartChangeType(n, rx + nx, ry + ny, Pt.BRMT);
                                        parts[n].Temp = Restrict(parts[n].Temp + 1000.0f, MinTemp, MaxTemp);
                                    }
                                    break;
                                case Pt.WIFI:
                                    if (sim.Random.Uniform01() < prob_randWIFI)
                                    {
                                        // Randomize channel
                                        parts[n].Temp = (float) sim.Random.Between(0, (int) MaxTemp - 1);
                                    }
                                    //@ EMP + WIFI -> EMP + BREC
                                    if (sim.Random.Uniform01() < prob_breakWIFI)
                                    {
                                        sim.CreatePart(n, rx + nx, ry + ny, Pt.BREC);
                                        parts[n].Temp = Restrict(parts[n].Temp + 1000.0f, MinTemp, MaxTemp);
                                    }
                                    continue;
                                default:
                                    break;
                                }
                            }
                            switch (ntype)
                            {
                            case Pt.SWCH:
                                //@ EMP + SWCH -> EMP + BREC
                                if (sim.Random.Uniform01() < prob_breakSWCH)
                                    sim.PartChangeType(n, rx + nx, ry + ny, Pt.BREC);
                                Heat(sim, temp_SWCH, 2000.0f, ref parts[n]);
                                break;
                            case Pt.ARAY:
                                //@ EMP + ARAY -> EMP + BREC
                                if (sim.Random.Uniform01() < prob_breakARAY)
                                {
                                    sim.CreatePart(n, rx + nx, ry + ny, Pt.BREC);
                                    parts[n].Temp = Restrict(parts[n].Temp + 1000.0f, MinTemp, MaxTemp);
                                }
                                break;
                            case Pt.DLAY:
                                if (sim.Random.Uniform01() < prob_randDLAY)
                                {
                                    // Randomize delay
                                    parts[n].Temp = sim.Random.Between(0, 255) + 273.15f;
                                }
                                break;
                            default:
                                break;
                            }
                        }
            }
        }
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        if (cpart.Life != 0)
        {
            look.Red = (int) (cpart.Life * 1.5);
            look.Green = (int) (cpart.Life * 1.5);
            look.Blue = 200 - cpart.Life;
        }
    }
}
