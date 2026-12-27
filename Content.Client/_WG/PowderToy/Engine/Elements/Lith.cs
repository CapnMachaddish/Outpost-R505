// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/LITH.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Lith
{
    public static PowderElement Define() => new()
    {
        Name = "LITH",
        Colour = 0xB6AABF,
        MenuVisible = true,
        MenuSection = PowderMenu.Explosive,
        Enabled = true,
        Advection = 0.2f,
        AirDrag = 0.01f * Cfds,
        AirLoss = 0.96f,
        Loss = 0.95f,
        Collision = -0.1f,
        Gravity = 0.2f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Falldown = 1,
        Hardness = 14,
        Weight = 17,
        HeatConduct = 70,
        Properties = Props.Powder | Props.LifeDec,
        HighTemperature = 453.65f,
        HighTemperatureTransition = Pt.LAVA,
        Update = Update,
        Graphics = Graphics,
    };

    /*

    tmp2: carbonation factor
    life: burn timer above 1000, spark cooldown timer otherwise
    tmp: hydrogenation factor
    ctype: absorbed energy

    For game reasons, baseline LITH has the reactions of both its pure form and
    its hydroxide, and also has basic li-ion battery-like behavior.
    It absorbs CO2 like its hydroxide form, but can only be converted into GLAS
    after having absorbed CO2.

    */

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        ref var self = ref parts[i];

        ref var hydrogenationFactor = ref self.Tmp;
        ref var burnTimer = ref self.Life;
        ref var carbonationFactor = ref self.Tmp2;
        ref var storedEnergy = ref self.Ctype;
        if (storedEnergy < 0)
        {
            storedEnergy = 0;
        }

        bool charged = false;
        bool discharged = false;
        for (int rx = -2; rx <= 2; ++rx)
        {
            for (int ry = -2; ry <= 2; ++ry)
            {
                if (rx != 0 || ry != 0)
                {
                    int neighborData = pmap[(y + ry) * XRes + x + rx];
                    if (neighborData == 0)
                    {
                        if (burnTimer > 1012 && sim.Random.Chance(1, 10))
                        {
                            //@ LITH -> LITH + FIRE
                            sim.CreatePart(-1, x + rx, y + ry, Pt.FIRE);
                        }
                        continue;
                    }
                    ref var neighbor = ref parts[Id(neighborData)];

                    var pavg = sim.PartsAvg(i, Id(neighborData), Pt.INSL);

                    switch (Typ(neighborData))
                    {
                    case Pt.SLTW:
                    case Pt.WTRV:
                    case Pt.WATR:
                    case Pt.DSTW:
                    case Pt.CBNW:
                        if (burnTimer > 1016)
                        {
                            //@ LITH + SLTW/WATR/DSTW/CBNW -> LITH + WTRV
                            sim.PartChangeType(Id(neighborData), x + rx, y + ry, Pt.WTRV);
                            neighbor.Temp = 440.0f;
                            continue;
                        }
                        if (hydrogenationFactor + carbonationFactor >= 10)
                        {
                            continue;
                        }
                        //@ LITH + SLTW/WTRV/WATR/DSTW/CBNW -> LITH + H2
                        if (self.Temp > 440.0f)
                        {
                            burnTimer = 1024 + (storedEnergy > 24 ? 96 : storedEnergy * 4);
                            sim.PartChangeType(Id(neighborData), x + rx, y + ry, Pt.H2);
                            hydrogenationFactor = 10;
                        }
                        else
                        {
                            self.Temp = Restrict(self.Temp + 20.365f + storedEnergy * storedEnergy * 1.5f, MinTemp, MaxTemp);
                            sim.PartChangeType(Id(neighborData), x + rx, y + ry, Pt.H2);
                            hydrogenationFactor += 1;
                        }
                        break;

                    case Pt.CO2:
                        if (hydrogenationFactor + carbonationFactor >= 10)
                        {
                            continue;
                        }
                        sim.KillPart(Id(neighborData));
                        carbonationFactor += 1;
                        break;

                    case Pt.SPRK:
                        if (pavg == Pt.INSL || pavg == Pt.RSSS)
                        {
                            break;
                        }
                        if (hydrogenationFactor + carbonationFactor >= 5)
                        {
                            continue; // too impure to do battery things.
                        }
                        if (neighbor.Ctype == Pt.PSCN && neighbor.Life == 3 && !charged && burnTimer == 0)
                        {
                            charged = true;
                        }
                        break;

                    case Pt.NSCN:
                        if (pavg == Pt.INSL || pavg == Pt.RSSS)
                        {
                            break;
                        }
                        if (neighbor.Life == 0 && storedEnergy > 0 && burnTimer == 0)
                        {
                            sim.PartChangeType(Id(neighborData), x + rx, y + ry, Pt.SPRK);
                            neighbor.Life = 4;
                            neighbor.Ctype = Pt.NSCN;
                            discharged = true;
                        }
                        break;

                    case Pt.FIRE:
                        if (self.Temp > 440.0f && sim.Random.Chance(1, 40) && hydrogenationFactor < 6)
                        {
                            burnTimer = 1013;
                            hydrogenationFactor += 1;
                        }
                        break;

                    case Pt.O2:
                        if (burnTimer > 1000 && sim.Random.Chance(1, 10))
                        {
                            //@ LITH + O2 -> 2xPLSM
                            sim.PartChangeType(i, x, y, Pt.PLSM);
                            sim.PartChangeType(Id(neighborData), x + rx, y + ry, Pt.PLSM);
                            sim.Air.Pressure[y / Cell * XCells + x / Cell] = (float) (sim.Air.Pressure[y / Cell * XCells + x / Cell] + 4.0);
                            return false;
                        }
                        break;
                    }
                }
            }
        }
        if (charged)
        {
            storedEnergy += 1;
            burnTimer = 8;
        }
        if (discharged)
        {
            storedEnergy -= 1;
            burnTimer = 8;
        }

        for (int trade = 0; trade < 9; ++trade)
        {
            int rx = sim.Random.Between(-3, 3);
            int ry = sim.Random.Between(-3, 3);
            if (rx != 0 || ry != 0)
            {
                int neighborData = pmap[(y + ry) * XRes + x + rx];
                if (Typ(neighborData) != Pt.LITH)
                {
                    continue;
                }
                ref var neighbor = ref parts[Id(neighborData)];

                ref var neighborStoredEnergy = ref neighbor.Ctype;
                // Transfer overcharge explosion status to nearby LITH
                if (burnTimer < 1000 && storedEnergy > 90 && neighbor.Life > 1000)
                    burnTimer = 1024;
                if (storedEnergy > neighborStoredEnergy)
                {
                    int transfer = storedEnergy - neighborStoredEnergy;
                    transfer -= transfer / 2;
                    neighborStoredEnergy += transfer;
                    storedEnergy -= transfer;
                    break;
                }
            }
        }

        // Overcharged - begin explosion
        if (burnTimer < 1000 && storedEnergy >= 100)
            burnTimer = 1024;
        if (burnTimer == 1000)
        {
            burnTimer = 0;
            sim.PartChangeType(i, x, y, Pt.LAVA);
            if (carbonationFactor < 3)
            {
                self.Temp = Restrict(500.0f + storedEnergy * 10, MinTemp, MaxTemp);
                //@ LITH -> LAVA(LITH)
                self.Ctype = Pt.LITH;
            }
            else
            {
                self.Temp = Restrict(2000.0f + storedEnergy * 10, MinTemp, MaxTemp);
                //@ LITH -> LAVA(GLAS)
                self.Ctype = Pt.GLAS;
            }
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        // Exploding lith
        if (cpart.Life >= 1000)
        {
            Rgb colour = 0xFFA040;
            look.Red = colour.Red;
            look.Green = colour.Green;
            look.Blue = colour.Blue;
            look.Mode |= PixelMode.Flare | PixelMode.Glow;
        }
        // Charged lith
        else if (cpart.Ctype > 0)
        {
            int mult = ren.Random.Between(cpart.Ctype / 3, cpart.Ctype) / 15;
            mult = Min(6, mult);
            look.Red -= 30 * mult;
            look.Blue += 20 * mult;
            look.Mode |= PixelMode.Flare | PixelMode.Glow;
        }
    }
}
