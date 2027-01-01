using System.Numerics;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Shuttles.Components;
using Content.Shared._Crescent.ShipShields;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.ShipTactics;

/// <summary>
/// Which side of its hull a ship shows its target. A line ship weighs the guns that bear on each side, the hull that
/// lies between that side and its helm, main engines and shield, and the hits it has already taken there, so it turns
/// a shot-up side away and keeps fighting; a wolf does the same only while it falls back.
/// </summary>
public sealed partial class WGShipTacticsSystem
{
    /// <summary>What is left of a side's hits each time the packs are worked out: half are forgotten in about two minutes, as the crew mends.</summary>
    private const float WearKept = 0.995f;

    /// <summary>What a hit counts for on the sides next to the one it landed on.</summary>
    private const float WearSpill = 0.5f;

    /// <summary>The hits on the side a ship turns away that are worth a word on the radio.</summary>
    private const float WearSaid = 2f;

    /// <summary>What guns that bear count for while a ship falls back, against what they count for in the fight.</summary>
    private const float BackGuns = 0.25f;

    /// <summary>How long a hull's cover over its vitals is kept before it is worked out again.</summary>
    private static readonly TimeSpan VitalsLifetime = TimeSpan.FromSeconds(30);

    private static readonly float[] NoWear = new float[WGPilotDutySystem.Sectors];
    private readonly int[] _guns = new int[WGPilotDutySystem.Sectors];

    private readonly Dictionary<EntityUid, float[]> _wear = new();
    private readonly Dictionary<EntityUid, (TimeSpan Until, float[] Armour)> _vitals = new();
    private readonly List<Vector2> _points = new();

    /// <summary>A hit on a fighting ship is put down to the side that looked at the ship that fired, and one on a defended hull to its attacker.</summary>
    private void OnHullHit(ref WGCrewHullHitEvent args)
    {
        Tally(args.Grid, args.AttackerGrid, args.Damage);
        if (!_members.ContainsKey(args.Grid) && !_wear.ContainsKey(args.Grid)
            || args.AttackerGrid == args.Grid || TerminatingOrDeleted(args.AttackerGrid) || TerminatingOrDeleted(args.Grid))
            return;

        if (!_wear.TryGetValue(args.Grid, out var wear))
            _wear[args.Grid] = wear = new float[WGPilotDutySystem.Sectors];

        var side = Side(args.Grid, _transform.GetWorldPosition(args.AttackerGrid));
        wear[side] += 1f;
        wear[(side + 1) % wear.Length] += WearSpill;
        wear[(side + wear.Length - 1) % wear.Length] += WearSpill;
    }

    /// <summary>The side of a hull that looks at a point in the world.</summary>
    private int Side(EntityUid grid, Vector2 world)
    {
        var centre = TryComp<MapGridComponent>(grid, out var hull) ? hull.LocalAABB.Center : Vector2.Zero;
        var away = Vector2.Transform(world, _transform.GetInvWorldMatrix(grid)) - centre;
        var best = 0;
        var most = float.MinValue;
        for (var i = 0; i < WGPilotDutySystem.Sectors; i++)
        {
            var along = Vector2.Dot(away, WGPilotDutySystem.SectorVector(i));
            if (along <= most)
                continue;

            most = along;
            best = i;
        }

        return best;
    }

    /// <summary>Lets old hits fade, as crews mend their hulls.</summary>
    private void Mend()
    {
        foreach (var wear in _wear.Values)
        {
            for (var i = 0; i < wear.Length; i++)
                wear[i] *= WearKept;
        }
    }

    /// <summary>
    /// For each side of a hull, how much of the hull lies between it and the nearest of the ship's vitals (its helm,
    /// main engines and shield), from 0 to 1. A hull with none of them scores every side alike.
    /// </summary>
    private float[] Armour(EntityUid grid, TimeSpan now)
    {
        if (_vitals.TryGetValue(grid, out var known) && now < known.Until)
            return known.Armour;

        var armour = new float[WGPilotDutySystem.Sectors];
        _points.Clear();
        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid && xform.Anchored)
                _points.Add(xform.LocalPosition);
        }

        var shields = EntityQueryEnumerator<ShipShieldEmitterComponent, TransformComponent>();
        while (shields.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid)
                _points.Add(xform.LocalPosition);
        }

        if (EnginePoint(grid, now) is { } engines)
            _points.Add(engines);

        if (_points.Count == 0 || !TryComp<MapGridComponent>(grid, out var hull))
        {
            Array.Fill(armour, 0.5f);
        }
        else
        {
            var box = hull.LocalAABB;
            var half = MathF.Max(box.Size.Length() / 2f, 1f);
            for (var i = 0; i < armour.Length; i++)
            {
                var least = float.MaxValue;
                foreach (var point in _points)
                    least = MathF.Min(least, WGPackGeometry.Depth(point, WGPilotDutySystem.SectorVector(i), box.BottomLeft, box.TopRight));
                armour[i] = Math.Clamp(least / half, 0f, 1f);
            }
        }

        _vitals[grid] = (now + VitalsLifetime, armour);
        return armour;
    }

    /// <summary>The side a ship is to show its target, or null for its best armed one.</summary>
    private Angle? Facing(Fighter ship, Member member, Slot slot)
    {
        var back = member.Stance == WGTacticStance.Withdraw;
        if (!ship.Doctrine.UsesArmour || slot.Ram || member.Role != WGTacticRole.Line && !back)
        {
            member.Facing = -1;
            return null;
        }

        var now = _timing.CurTime;
        var wear = _wear.GetValueOrDefault(ship.Grid) ?? NoWear;
        // A side's neighbours count for half, so the middle of a wide arc of fire beats its edge.
        var clear = _pilots.GunSectors(ship.Grid);
        for (var i = 0; i < _guns.Length; i++)
            _guns[i] = clear[i] * 2 + clear[(i + 1) % clear.Length] + clear[(i + clear.Length - 1) % clear.Length];
        var side = WGPackGeometry.Face(_guns, Armour(ship.Grid, now), wear,
            ship.Doctrine.FacingGuns * (back ? BackGuns : 1f), ship.Doctrine.FacingArmour, ship.Doctrine.FacingWear, member.Facing);
        if (side >= 0 && member.Facing >= 0 && side != member.Facing && wear[member.Facing] >= WearSaid
            && _packs.TryGetValue(member.Pack, out var pack))
        {
            _numob.Log(ship.Pilot, "ShipTurn", score: wear[member.Facing]);
            if (pack.Ships.Count > 1)
                Say(pack, ship.Grid, "turn", now, quiet: 60f);
        }

        member.Facing = side;
        return side >= 0 ? WGPilotDutySystem.SectorSide(side) : null;
    }
}
