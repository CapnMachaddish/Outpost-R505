// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/PRTI.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderTables;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Prti
{
    public static PowderElement Define() => new()
    {
        Name = "PRTI",
        Colour = 0xEB5917,
        MenuVisible = true,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = -0.005f * Cfds,
        Hardness = 0,
        Weight = 100,
        HeatConduct = 0,
        Properties = Props.Solid,
        Update = Update,
        Graphics = Graphics,
    };

    /*these are the count values of where the particle gets stored, depending on where it came from
    0 1 2
    7 . 3
    6 5 4
    PRTO does (count+4)%8, so that it will come out at the opposite place to where it came in
    PRTO does +/-1 to the count, so it doesn't jam as easily
    */

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int fe = 0;

        parts[i].Tmp = (int) ((parts[i].Temp - 73.15f) / 100 + 1);
        if (parts[i].Tmp >= Channels)
            parts[i].Tmp = Channels - 1;
        else if (parts[i].Tmp < 0)
            parts[i].Tmp = 0;

        for (int count = 0; count < 8; count++)
        {
            int rx = PortalX[count];
            int ry = PortalY[count];
            if (rx != 0 || ry != 0)
            {
                int r = pmap[(y + ry) * XRes + x + rx];
                if (r == 0 || Typ(r) == Pt.STOR)
                    fe = 1;
                if (r == 0 || ((elements[Typ(r)].Properties & (Props.Powder | Props.Liquid | Props.Gas | Props.Energy)) == 0 && Typ(r) != Pt.SPRK && Typ(r) != Pt.STOR))
                {
                    r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        continue;
                }

                if (Typ(r) == Pt.STKM || Typ(r) == Pt.STKM2 || Typ(r) == Pt.FIGH)
                    continue;// Handling these is a bit more complicated, and is done in STKM_interact()

                if (Typ(r) == Pt.SOAP)
                    Soap.Detach(sim, Id(r));

                for (int nnx = 0; nnx < 80; nnx++)
                    if (sim.Portals[parts[i].Tmp, count, nnx].Type == 0)
                    {
                        if (Typ(r) == Pt.STOR)
                        {
                            if (sim.IsElement(parts[Id(r)].Tmp) && (elements[parts[Id(r)].Tmp].Properties & (Props.Powder | Props.Liquid | Props.Gas | Props.Energy)) != 0)
                            {
                                // STOR uses same format as PIPE, so we can use this function to do the transfer
                                Pipe.TransferPipeToPart(sim, ref parts[Id(r)], ref sim.Portals[parts[i].Tmp, count, nnx], true);
                                break;
                            }
                        }
                        else
                        {
                            sim.Portals[parts[i].Tmp, count, nnx] = parts[Id(r)];
                            if (Typ(r) == Pt.SPRK)
                                sim.PartChangeType(Id(r), x + rx, y + ry, parts[Id(r)].Ctype);
                            else
                                sim.KillPart(Id(r));
                            fe = 1;
                            break;
                        }
                    }
            }
        }

        if (fe != 0) {
            var orbd = new int[] {0, 0, 0, 0}; //Orbital distances
            var orbl = new int[] {0, 0, 0, 0}; //Orbital locations
            if (sim.Parts[i].Life == 0) parts[i].Life = (int) sim.Random.Gen();
            if (sim.Parts[i].Ctype == 0) parts[i].Ctype = (int) sim.Random.Gen();
            GetOrbits(parts[i].Life, parts[i].Ctype, orbd, orbl);
            for (int r = 0; r < 4; r++) {
                if (orbd[r] > 1) {
                    orbd[r] -= 12;
                    if (orbd[r] < 1) {
                        orbd[r] = sim.Random.Between(128, 255);
                        orbl[r] = sim.Random.Between(0, 254);
                    } else {
                        orbl[r] += 2;
                        orbl[r] = orbl[r] % 255;
                    }
                } else {
                    orbd[r] = sim.Random.Between(128, 255);
                    orbl[r] = sim.Random.Between(0, 254);
                }
            }
            SetOrbits(ref parts[i].Life, ref parts[i].Ctype, orbd, orbl);
        } else {
            parts[i].Life = 0;
            parts[i].Ctype = 0;
        }
        return false;
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.FireAlpha = 8;
        look.FireRed = 255;
        look.FireGreen = 0;
        look.FireBlue = 0;
        look.Mode |= PixelMode.DebugLines;
        look.Mode |= PixelMode.GravityIn;
        look.Mode &= ~PixelMode.All;
        look.Mode |= PixelMode.Add;
    }
}
