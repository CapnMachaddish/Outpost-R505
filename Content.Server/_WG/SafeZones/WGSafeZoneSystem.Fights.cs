using Content.Server.Shuttles.Events;
using Content.Shared._WG.SafeZones;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.SafeZones;

/// <summary>
/// Fights carried into a safe zone, pair by pair. Two ships that each hit the other outside may go on inside for as long as
/// both keep shooting. A ship hit outside may answer inside, but its answer there makes no fight: whoever only shot at
/// someone who never shot back outside brings no fight in. A ship counts together with what was docked to it when the
/// fight began.
/// </summary>
public sealed partial class WGSafeZoneSystem
{
    /// <summary>How far past the edge a ship has to go to have left, so one on the edge doesn't end a fight by drifting, in metres.</summary>
    private const float LeaveMargin = 50f;

    /// <summary>How many times a ship's shots may stray onto the station in one fight, counted once a second at most.</summary>
    private const int MaxStrays = 6;

    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(1);

    private readonly List<Fight> _fights = new();

    /// <summary>Who is still allowed a few seconds of fire at a ship the station has just disarmed.</summary>
    private readonly List<(Side Shooter, Side Target, TimeSpan Until)> _stopping = new();
    private readonly HashSet<EntityUid> _alongside = new();
    private readonly Stack<EntityUid> _walk = new();
    private TimeSpan _nextWatch;
    private TimeSpan _fightLapse;

    /// <summary>What two ships have done to each other.</summary>
    private sealed class Fight(Side first, Side second)
    {
        public readonly Side First = first;
        public readonly Side Second = second;

        /// <summary>Each hit the other outside the zones, so both may go on inside.</summary>
        public bool Open;
    }

    /// <summary>One ship's part in a fight.</summary>
    private sealed class Side(EntityUid ship, HashSet<EntityUid> docked)
    {
        /// <summary>The biggest of the ships that were docked together, which the side goes by.</summary>
        public readonly EntityUid Ship = ship;

        /// <summary>That ship and all that was docked to it when the fight began. A craft that docks on later isn't in it.</summary>
        public readonly HashSet<EntityUid> Docked = docked;

        /// <summary>When it last hit the other, or fired in a zone while the fight was on.</summary>
        public TimeSpan? Last;

        /// <summary>It has been inside a zone during the fight, so going out again ends it.</summary>
        public bool Entered;

        /// <summary>How often it has hit the station.</summary>
        public int Strays;
    }

    /// <summary>
    /// Lists a ship and every ship docked to it, directly or through another. It stops at a station, so ships that share one
    /// don't count as docked together.
    /// </summary>
    private void ListAlongside(EntityUid ship, HashSet<EntityUid> into)
    {
        into.Clear();
        into.Add(ship);
        _walk.Clear();
        _walk.Push(ship);
        while (_walk.TryPop(out var at))
        {
            foreach (var dock in _docking.GetDocks(at))
            {
                if (dock.Comp.DockedWith is { } other && !TerminatingOrDeleted(other) && Transform(other).GridUid is { } next
                    && IsShip(next) && into.Add(next))
                    _walk.Push(next);
            }
        }
    }

    /// <summary>Starts a side of a fight from any of the ships docked together.</summary>
    private Side MakeSide(EntityUid ship)
    {
        var docked = new HashSet<EntityUid>();
        ListAlongside(ship, docked);
        var biggest = ship;
        var most = 0f;
        foreach (var grid in docked)
        {
            if (!TryComp<PhysicsComponent>(grid, out var body) || body.FixturesMass <= most)
                continue;

            most = body.FixturesMass;
            biggest = grid;
        }

        return new Side(biggest, docked);
    }

    /// <summary>Whether a grid is a side's ship, or one that was docked to it when the fight began and still is.</summary>
    private bool Covers(Side side, EntityUid grid)
    {
        if (side.Ship == grid)
            return true;

        if (!side.Docked.Contains(grid) || TerminatingOrDeleted(grid))
            return false;

        ListAlongside(grid, _alongside);
        return _alongside.Contains(side.Ship);
    }

    /// <summary>A grid's own side of a fight and the other, or null if it has no part in it.</summary>
    private (Side Own, Side Other)? SidesOf(Fight fight, EntityUid grid)
    {
        if (Covers(fight.First, grid))
            return (fight.First, fight.Second);

        return Covers(fight.Second, grid) ? (fight.Second, fight.First) : null;
    }

    /// <summary>Remembers that a ship hit another with both outside the zones. Once each has, they are fighting.</summary>
    private void NoteHitOutside(EntityUid shooter, EntityUid target)
    {
        var now = _timing.CurTime;
        for (var i = _fights.Count - 1; i >= 0; i--)
        {
            var fight = _fights[i];
            if (SidesOf(fight, shooter) is not { } sides || !Covers(sides.Other, target))
                continue;

            if (IsOver(fight))
            {
                _fights.RemoveAt(i);
                continue;
            }

            sides.Own.Last = now;
            fight.Open |= IsRecent(sides.Other);
            return;
        }

        var own = MakeSide(shooter);
        own.Last = now;
        _fights.Add(new Fight(own, MakeSide(target)));
    }

    /// <summary>
    /// Whether a ship's fire is part of a fight it carried in, or its answer to a hit it took outside. Fire at nobody in
    /// particular passes if any of its fights is on; a hit only for the ship it hit. Only a shot that counts keeps the
    /// fight going.
    /// </summary>
    private bool FightsOn(EntityUid ship, EntityUid? target, bool counts)
    {
        var fights = false;
        foreach (var fight in _fights)
        {
            if (IsOver(fight) || SidesOf(fight, ship) is not { } sides || target is { } struck && !Covers(sides.Other, struck))
                continue;

            if (!fight.Open)
            {
                // Only the other's hit gives it the right to answer, and answering doesn't make this a fight.
                fights |= IsRecent(sides.Other);
                continue;
            }

            fights = true;
            if (counts)
                sides.Own.Last = _timing.CurTime;
        }

        return fights;
    }

    /// <summary>Whether a hit on the station is one of the few that may stray from a fight.</summary>
    private bool IsStray(EntityUid ship)
    {
        foreach (var fight in _fights)
        {
            if (fight.Open && !IsOver(fight) && SidesOf(fight, ship) is { } sides)
                return ++sides.Own.Strays <= MaxStrays;
        }

        return false;
    }

    /// <summary>Ends every fight a grid has a part in.</summary>
    private void EndFights(EntityUid grid)
    {
        for (var i = _fights.Count - 1; i >= 0; i--)
        {
            if (SidesOf(_fights[i], grid) != null)
                _fights.RemoveAt(i);
        }
    }

    /// <summary>
    /// Ends every fight of a ship whose guns the station has locked. Whoever was free to shoot at it is told to stop, and has
    /// the grace to do it in.
    /// </summary>
    private void StopFights(Entity<WGSafeZoneComponent> zone, EntityUid grid)
    {
        for (var i = _fights.Count - 1; i >= 0; i--)
        {
            var fight = _fights[i];
            if (SidesOf(fight, grid) is not { } sides)
                continue;

            _fights.RemoveAt(i);
            if (IsOver(fight) || !fight.Open && !IsRecent(sides.Own))
                continue;

            _stopping.Add((sides.Other, sides.Own, _timing.CurTime + zone.Comp.Grace));
            var opponent = sides.Other.Ship;
            if (_holders.ContainsKey(opponent) || IsExempt(opponent))
                continue;

            Hail(zone, opponent, Loc.GetString("wg-safe-zone-fight-over", ("ship", _pa.GetShipName(opponent)),
                    ("other", _pa.GetShipName(sides.Own.Ship)), ("seconds", (int) zone.Comp.Grace.TotalSeconds)),
                Loc.GetString("wg-safe-zone-warning-popup", ("station", Name(zone))));
        }
    }

    /// <summary>Whether a ship is still in the few seconds it has to stop shooting at one the station has disarmed.</summary>
    private bool IsStopping(EntityUid ship, EntityUid? struck)
    {
        foreach (var (shooter, target, until) in _stopping)
        {
            if (_timing.CurTime < until && Covers(shooter, ship) && (struck is not { } hit || Covers(target, hit)))
                return true;
        }

        return false;
    }

    /// <summary>A jump ends the fights of the ship and of all that goes with it.</summary>
    private void OnFtlStarted(ref FTLStartedEvent args)
    {
        if (_fights.Count > 0)
            EndFights(args.Entity);
    }

    /// <summary>Drops the fights that are over, and notes who has come inside, so leaving is seen with nobody firing.</summary>
    private void WatchFights(TimeSpan now)
    {
        if (now < _nextWatch)
            return;

        _nextWatch = now + WatchInterval;
        _fights.RemoveAll(IsOver);
        _stopping.RemoveAll(stop => now >= stop.Until);
        foreach (var fight in _fights)
        {
            fight.First.Entered |= IsInside(fight.First.Ship, 0f);
            fight.Second.Entered |= IsInside(fight.Second.Ship, 0f);
        }
    }

    /// <summary>
    /// Whether a fight is over: a ship is gone, on another map or out of the zone again, or one of them has stopped
    /// shooting. A hit that was never returned is forgotten in the same time.
    /// </summary>
    private bool IsOver(Fight fight)
    {
        if (TerminatingOrDeleted(fight.First.Ship) || TerminatingOrDeleted(fight.Second.Ship)
            || Transform(fight.First.Ship).MapUid != Transform(fight.Second.Ship).MapUid)
            return true;

        return fight.Open
            ? !IsRecent(fight.First) || !IsRecent(fight.Second) || HasLeft(fight.First) || HasLeft(fight.Second)
            : !IsRecent(fight.First) && !IsRecent(fight.Second);
    }

    private bool IsRecent(Side side)
    {
        return side.Last is { } last && _timing.CurTime - last < _fightLapse;
    }

    private bool HasLeft(Side side)
    {
        return side.Entered && !IsInside(side.Ship, LeaveMargin);
    }

    private bool IsInside(EntityUid ship, float margin)
    {
        return FindZone(Transform(ship).MapUid, Centre(ship), margin) != null;
    }

    private void OnFightLapse(float seconds)
    {
        _fightLapse = TimeSpan.FromSeconds(float.IsFinite(seconds) ? Math.Clamp(seconds, 0f, 3600f) : SafeZoneCVars.FightLapse.DefaultValue);
    }
}
