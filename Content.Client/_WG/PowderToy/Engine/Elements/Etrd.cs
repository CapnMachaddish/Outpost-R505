// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/ETRD.cpp. See LICENSE.txt.

using System.Linq;
using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Etrd
{
    public static PowderElement Define() => new()
    {
        Name = "ETRD",
        Colour = 0x404040,
        MenuVisible = true,
        MenuSection = PowderMenu.Elec,
        Enabled = true,
        Advection = 0.0f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.90f,
        Loss = 0.00f,
        Collision = 0.0f,
        Gravity = 0.0f,
        Diffusion = 0.00f,
        HotAir = 0.000f * Cfds,
        Hardness = 1,
        Weight = 100,
        HeatConduct = 251,
        Properties = Props.Solid | Props.Conducts | Props.LifeDec,
        ChangeType = ChangeType,
    };

    public static void ChangeType(PowderSimulation sim, int i, int x, int y, int from, int to)
    {
        if (sim.EtrdCountValid)
        {
            if (from == Pt.ETRD && sim.Parts[i].Life == 0)
                sim.EtrdLife0Count--;
            if (to == Pt.ETRD && sim.Parts[i].Life == 0)
                sim.EtrdLife0Count++;
        }
    }

    public static List<(Vec2i, int)> InitDeltaPos()
    {
        const int maxLength = 12;
        var found = new List<(Vec2i, int)>();
        for (int ry = -maxLength; ry <= maxLength; ry++)
            for (int rx = -maxLength; rx <= maxLength; rx++)
            {
                var d = new Vec2i(rx, ry);
                if (Abs(d.X) + Abs(d.Y) <= maxLength)
                    found.Add((d, (int) Hypot(d.X, d.Y)));
            }
        // OrderBy keeps the order of equal lengths, as the original's sort does.
        return found.OrderBy(d => d.Item2).ToList();
    }
    private static readonly List<(Vec2i, int)> Nearby = InitDeltaPos();

    public static int NearestSparkablePart(PowderSimulation sim, int targetId)
    {
        if (sim.ElementTotals[Pt.ETRD] == 0)
            return -1;
        if (sim.EtrdCountValid && sim.EtrdLife0Count <= 0)
            return -1;

        var parts = sim.Parts;
        if (parts[targetId].Tmp2 != 0 && parts[targetId].Tmp > parts[targetId].Tmp2) // Invalid range if max is set
            return -1;

        int maxDistance = (int) Hypot(XRes, YRes);
        int foundDistance = parts[targetId].Tmp2 != 0 ? Min(parts[targetId].Tmp2, maxDistance) : maxDistance; // tmp2 sets max distance
        int foundI = -1;
        var targetPos = new Vec2i((int) parts[targetId].X, (int) parts[targetId].Y);

        if (sim.EtrdCountValid)
        {
            // countLife0 doesn't need recalculating, so just focus on finding the nearest particle

            // If the simulation contains lots of particles, check near the target position first since going through all particles will be slow.
            // Threshold = number of positions checked, *2 because it's likely to access memory all over the place (less cache friendly) and there's extra logic needed
            // TODO: probably not optimal if excessive stacking is used
            if (sim.Active > Nearby.Count * 2)
            {
                foreach (var (offset, checkDistance) in Nearby)
                {
                    var checkPos = targetPos + offset;
                    if (parts[targetId].Tmp >= checkDistance) // tmp sets min distance
                    {
                        continue;
                    }
                    if (foundDistance < checkDistance)
                    {
                        // deltaPos is sorted in order of ascending length, so foundDistance < checkDistance means all later items are further away.
                        break;
                    }
                    if (InBounds(checkPos.X, checkPos.Y) && checkDistance <= foundDistance)
                    {
                        int r = sim.Map[checkPos.Y * XRes + checkPos.X];
                        if (r != 0 && Typ(r) == Pt.ETRD && parts[Id(r)].Life == 0 && Id(r) != targetId && checkDistance < foundDistance)
                        {
                            foundDistance = checkDistance;
                            foundI = Id(r);
                        }
                    }
                }
            }
            // If neighbor search didn't find a suitable particle, search all particles
            if (foundI < 0)
            {
                for (int i = 0; i < sim.Active; i++)
                {
                    if (parts[i].Type == Pt.ETRD && parts[i].Life == 0)
                    {
                        var checkPos = new Vec2i((int) parts[i].X - targetPos.X, (int) parts[i].Y - targetPos.Y);
                        int checkDistance = (int) Hypot(checkPos.X, checkPos.Y);
                        if (checkDistance < foundDistance && checkDistance > parts[targetId].Tmp && i != targetId) // tmp sets min distance
                        {
                            foundDistance = checkDistance;
                            foundI = i;
                        }
                    }
                }
            }
        }
        else
        {
            // Recalculate countLife0, and search for the closest suitable particle
            int countLife0 = 0;
            for (int i = 0; i < sim.Active; i++)
            {
                if (parts[i].Type == Pt.ETRD && parts[i].Life == 0)
                {
                    countLife0++;
                    var checkPos = new Vec2i((int) parts[i].X - targetPos.X, (int) parts[i].Y - targetPos.Y);
                    int checkDistance = (int) Hypot(checkPos.X, checkPos.Y);
                    if (checkDistance < foundDistance && checkDistance > parts[targetId].Tmp && i != targetId) // tmp sets min distance
                    {
                        foundDistance = checkDistance;
                        foundI = i;
                    }
                }
            }
            sim.EtrdLife0Count = countLife0;
            sim.EtrdCountValid = true;
        }
        return foundI;
    }
}
