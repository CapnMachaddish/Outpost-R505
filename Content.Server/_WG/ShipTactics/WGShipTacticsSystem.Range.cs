using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Shuttles.Components;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.ShipTactics;

/// <summary>
/// Ships that shoot from further off than a pack can shoot back. A ship under such fire closes at full speed, and
/// breaks off out of the attacker's reach when it isn't gaining on it. An attacker standing off outside the pack's
/// fight has a wolf or two sent after it while the rest fight on.
/// </summary>
public sealed partial class WGShipTacticsSystem
{
    [Dependency] private WGGunnerDutySystem _gunners = default!;

    /// <summary>The longest a wolf hunts one attacker, and how long it, or a pack whose hunter could not catch one, then leaves off.</summary>
    private static readonly TimeSpan HuntLength = TimeSpan.FromSeconds(150);
    private static readonly TimeSpan HuntRest = TimeSpan.FromSeconds(90);

    /// <summary>How long a wolf has to turn on the attacker it is sent after.</summary>
    private static readonly TimeSpan HuntTurn = TimeSpan.FromSeconds(15);

    /// <summary>How long a ship that has broken off fights on before it may break off again.</summary>
    private static readonly TimeSpan BreakRest = TimeSpan.FromSeconds(90);

    /// <summary>How far from the rest of its pack a wolf follows an attacker.</summary>
    private const float HuntLeash = 5000f;

    /// <summary>The ships from which a pack sends two wolves after one attacker.</summary>
    private const int PairHunt = 5;

    /// <summary>How far outside its place, as a multiple of it, a ship still closes at full speed.</summary>
    private const float CloseSlack = 1.25f;

    /// <summary>The vessel a ship has been sent after away from its pack's fight, if any.</summary>
    public EntityUid? QuarryOf(EntityUid grid) => _members.TryGetValue(grid, out var member) ? member.Quarry : null;

    /// <summary>Whether a ship is out hunting away from its pack's fight, or not yet back from it.</summary>
    private bool Away(EntityUid grid) => _members.TryGetValue(grid, out var member) && (member.Quarry != null || member.Returning != null);

    /// <summary>The ships of a pack that are in its own fight, or all of them when every one is out hunting or on its way back.</summary>
    private List<Fighter> Main(List<Fighter> ships)
    {
        var main = ships.Where(s => !Away(s.Grid)).ToList();
        return main.Count > 0 ? main : ships;
    }

    /// <summary>Notes which ships are under fire from past their own guns, and has those that can't close break off.</summary>
    private void Ranges(Pack pack, List<Fighter> ships, TimeSpan now)
    {
        var own = 0f;
        foreach (var ship in ships)
        {
            var member = _members[ship.Grid];
            var reach = Reach(ship.Grid);
            own = MathF.Max(own, reach);
            var gap = (Centre(ship.Target) - _transform.GetWorldPosition(ship.Grid)).Length();
            member.Outranged = WGPackGeometry.Outranged(gap, reach) && _alerts.FiredShipGuns(ship.Grid, ship.Crew.Group, ship.Target);
            if (!member.Outranged || member.Stance is WGTacticStance.Withdraw or WGTacticStance.Ram)
            {
                member.ClosingOn = null;
                continue;
            }

            if (member.ClosingOn != ship.Target)
            {
                (member.ClosingOn, member.ClosingSince, member.ClosingFrom) = (ship.Target, now, gap);
                continue;
            }

            var trial = ship.Doctrine.CloseTrial;
            if (trial <= 0f || member.Temper == WGTacticTemper.Reckless || now < member.ClosingSince + TimeSpan.FromSeconds(trial))
                continue;

            var gaining = WGPackGeometry.Gaining(member.ClosingFrom, gap, reach);
            member.ClosingOn = null;
            if (gaining)
                continue;

            if (member.Quarry is { } quarry)
            {
                pack.Escaped[quarry] = now + HuntRest;
                EndHunt(pack, ship, member, now);
            }
            else if (now >= member.NextBreak)
                BreakOff(pack, ship, member, gap, now);
        }

        // Holding at the edge of its own reach is no defence against longer guns.
        pack.Outreached = own > 0f && pack.Focus is { } focus && WGPackGeometry.Outranged(_gunners.ShipReach(focus), own);
    }

    /// <summary>Turns a ship away from a target it can neither hit nor catch, until it is out of that one's reach.</summary>
    private void BreakOff(Pack pack, Fighter ship, Member member, float gap, TimeSpan now)
    {
        member.Stance = WGTacticStance.Withdraw;
        member.WithdrewAt = now;
        member.Until = now + TimeSpan.FromSeconds(ship.Doctrine.BreakTime);
        member.NextWithdraw = member.Until;
        member.NextBreak = member.Until + BreakRest;
        member.Clear = WGPackGeometry.Clear(_gunners.ShipReach(ship.Target), gap);
        _numob.Log(ship.Pilot, "ShipBreakOff", score: gap);
        Say(pack, ship.Grid, "outranged", now, quiet: 60f, foe: ship.Target);
    }

    /// <summary>
    /// Sends wolves after attackers that stand off outside the pack's fight, past the reach of its guns, and calls back
    /// those whose quarry is gone, has stopped or has got away.
    /// </summary>
    private void Hunt(Pack pack, List<Fighter> ships, Fighter leader, TimeSpan now)
    {
        var together = pack.Play is WGTacticPlay.Wheel or WGTacticPlay.Leapfrog;
        var middle = Middle(Main(ships));
        foreach (var ship in ships)
        {
            var member = _members[ship.Grid];
            if (member.Quarry is not { } quarry)
                continue;

            // One whose own orders keep it on the pack's target gives its place to another.
            var stuck = ship.Target != quarry && now >= member.HuntUntil - HuntLength + HuntTurn;
            if (together || stuck || quarry == pack.Focus || now >= member.HuntUntil || Hurt(ship, member) || member.Hull < RunHull
                || !_alerts.IsHostileShip(ship.Grid, ship.Crew.Group, quarry)
                || (_transform.GetWorldPosition(ship.Grid) - middle).Length() > HuntLeash)
                EndHunt(pack, ship, member, now);
        }

        var away = ships.Count(s => _members[s.Grid].Quarry != null);
        if (together || away >= leader.Doctrine.Hunters || (away + 1) * 2 > ships.Count || pack.Focus is not { } focus)
            return;

        if (Sniper(pack, ships, focus, middle, now) is not { } foe)
            return;

        var at = Centre(foe);
        var free = ships.Where(s => _members[s.Grid] is { Role: WGTacticRole.Wolf, Quarry: null } member
                                    && member.Stance is not (WGTacticStance.Withdraw or WGTacticStance.Ram)
                                    && s.Grid != pack.Bait && now >= member.NextHunt && member.Hull >= RunHull && !Hurt(s, member)
                                    && _alerts.IsHostileShip(s.Grid, s.Crew.Group, foe))
            .OrderBy(s => (_transform.GetWorldPosition(s.Grid) - at).LengthSquared()).ToList();
        if (free.Count == 0)
            return;

        var sent = free[0];
        var hunter = _members[sent.Grid];
        hunter.Quarry = foe;
        hunter.HuntUntil = now + HuntLength;
        _numob.Log(sent.Pilot, "ShipHunt", score: (at - middle).Length());
        Say(pack, sent.Grid, "hunt", now, quiet: 30f, foe: foe);
    }

    /// <summary>The nearest vessel firing on a pack from past the reach of the ship it hits that hasn't been seen to yet.</summary>
    private EntityUid? Sniper(Pack pack, List<Fighter> ships, EntityUid focus, Vector2 middle, TimeSpan now)
    {
        var wanted = ships.Count >= PairHunt ? 2 : 1;
        EntityUid? nearest = null;
        var best = HuntLeash;
        foreach (var ship in ships)
        {
            var reach = Reach(ship.Grid);
            foreach (var foe in _alerts.GetHostileShips(ship.Grid, ship.Crew.Group))
            {
                if (foe == focus || !_alerts.FiredShipGuns(ship.Grid, ship.Crew.Group, foe)
                    || pack.Escaped.TryGetValue(foe, out var until) && now < until)
                    continue;

                var at = Centre(foe);
                var distance = (at - middle).Length();
                if (distance >= best || !WGPackGeometry.Outranged((at - _transform.GetWorldPosition(ship.Grid)).Length(), reach)
                    || _fighters.Count(f => f.Target == foe || QuarryOf(f.Grid) == foe) >= wanted)
                    continue;

                best = distance;
                nearest = foe;
            }
        }

        return nearest;
    }

    /// <summary>Calls a hunter back to its pack's fight.</summary>
    private static void EndHunt(Pack pack, Fighter ship, Member member, TimeSpan now)
    {
        member.Returning = member.Quarry;
        member.Quarry = null;
        ship.Duty.FocusTarget = pack.Focus;
        member.NextHunt = now + HuntRest;
        member.ClosingOn = null;
    }

    /// <summary>Whether a ship is still well outside its place: it makes for it at full speed, not at its pace round the ring.</summary>
    private bool FarOut(Fighter ship, float radius)
    {
        var hulls = 0f;
        foreach (var grid in new[] { ship.Grid, ship.Target })
            hulls += TryComp<MapGridComponent>(grid, out var hull) ? hull.LocalAABB.Size.Length() / 2f : 0f;

        // Two large hulls are kept further apart than the ring asks for.
        var place = MathF.Max(radius, hulls + ship.Duty.Navigation.NavigationClearance);
        return (Centre(ship.Target) - _transform.GetWorldPosition(ship.Grid)).Length() > place * CloseSlack;
    }

    /// <summary>The speed a ship under fire it can't answer flies at: the best its hull can do, never less than its cruise.</summary>
    private float Flank(EntityUid grid, float cruise)
    {
        return MathF.Max(cruise, CompOrNull<ShuttleComponent>(grid)?.BaseMaxLinearVelocity ?? 0f);
    }
}
