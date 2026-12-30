using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server.NPC.Components;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.NPC.Systems;

/// <summary>
/// Numob mobs that are stuck stop short of a goal an ally already stands on, or step aside off the line they were
/// stuck on, since repathing from the same spot returns the same route into the same body.
/// </summary>
public sealed partial class NPCSteeringSystem
{
    /// <summary>How near a goal counts as there when someone else is standing on it.</summary>
    private const float MobStopShort = 1.5f;

    /// <summary>Sidesteps allowed in <see cref="MobUnstickWindow"/> before the mob gives up on the move.</summary>
    private const int MobUnstickLimit = 3;

    private static readonly TimeSpan MobUnstickWindow = TimeSpan.FromSeconds(10);

    private Dictionary<EntityUid, (TimeSpan Since, int Count)> _mobUnsticks = new();
    private readonly HashSet<Entity<MobStateComponent>> _mobUnstickMobs = new();

    /// <summary>The tile each sidestepping mob is headed for.</summary>
    private Dictionary<EntityUid, PathPoly> _mobSidesteps = new();

    /// <summary>Discard per-mob movement state and cached path polygons on round restart.</summary>
    internal void ClearMobSteering()
    {
        _mobUnsticks.Clear();
        _mobSidesteps.Clear();
        _shoveStarted.Clear();
        _mobSlipNear.Clear();
    }

    /// <summary>Settles or sidesteps a stuck mob; false leaves it to the usual repath and give-up.</summary>
    private bool TryUnstickMob(EntityUid uid, NPCSteeringComponent steering, TransformComponent xform, Vector2 direction,
        float targetDistance)
    {
        if (steering.DirectMove || !HasComp<NumobComponent>(uid)
            || HasComp<NPCMeleeCombatComponent>(uid) || HasComp<NPCRangedCombatComponent>(uid))
            return false;

        // An ally already holding the spot: the goal is a post or patrol point, not the patient or quarry under it.
        if (targetDistance <= steering.Range + MobStopShort && IsMobAt(uid, steering.Coordinates, alliesOnly: true))
        {
            steering.Status = SteeringStatus.InRange;
            ResetStuck(steering, xform.Coordinates);
            return true;
        }

        var now = _timing.CurTime;
        if (_mobUnsticks.TryGetValue(uid, out var tries) && now - tries.Since < MobUnstickWindow)
        {
            if (tries.Count >= MobUnstickLimit)
                return false;
        }
        else
        {
            tries = (now, 0);
        }

        // A path already on its way would land over the sidestep.
        if (steering.Pathfind || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp)
            || direction.LengthSquared() < 0.0001f)
            return false;

        // The direction is a world one; tiles are counted in the grid's own frame.
        var ahead = Vector2.Normalize((-_transform.GetWorldRotation(grid)).RotateVec(direction));
        var right = new Vector2(ahead.Y, -ahead.X);
        var mine = _mapSystem.TileIndicesFor(grid, gridComp, xform.Coordinates);
        foreach (var step in new[] { right, -right, right - ahead, -right - ahead, -ahead })
        {
            var offset = new Vector2i((int) MathF.Round(step.X), (int) MathF.Round(step.Y));
            if (offset == Vector2i.Zero)
                continue;

            var tile = mine + offset;
            if (!_mapSystem.TryGetTileRef(grid, gridComp, tile, out var turf) || turf.Tile.IsEmpty
                || _mobTurf.IsTileBlocked(grid, tile, CollisionGroup.MobMask, gridComp))
                continue;

            var centre = _mapSystem.GridTileToLocal(grid, gridComp, tile);
            if (IsMobAt(uid, centre) || _pathfindingSystem.GetPoly(centre) is not { } poly)
                continue;

            steering.CurrentPath.Clear();
            steering.CurrentPath.Enqueue(poly);
            ResetStuck(steering, xform.Coordinates);
            PruneMobUnsticks(now);
            _mobUnsticks[uid] = (tries.Since, tries.Count + 1);
            _mobSidesteps[uid] = poly;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Drops what no longer counts, once the tables grow: unstick tallies past their window, and sidesteps whose mob
    /// is gone or no longer heading for that tile. A mob still on its way keeps its waypoint.
    /// </summary>
    internal void PruneMobUnsticks(TimeSpan now)
    {
        if (_mobUnsticks.Count > 64)
        {
            foreach (var (other, tally) in _mobUnsticks)
            {
                if (now - tally.Since >= MobUnstickWindow)
                    _mobUnsticks.Remove(other);
            }
        }

        if (_mobSidesteps.Count <= 64)
            return;

        foreach (var (other, waypoint) in _mobSidesteps)
        {
            if (!TryComp<NPCSteeringComponent>(other, out var steering) || steering.CurrentPath.Count == 0
                || steering.CurrentPath.Peek() != waypoint)
                _mobSidesteps.Remove(other);
        }
    }

    /// <summary>Records a mob's sidestep waypoint, as a sidestep does (for tests).</summary>
    internal void TrackMobSidestep(EntityUid uid, PathPoly waypoint)
    {
        _mobSidesteps[uid] = waypoint;
    }

    /// <summary>
    /// Swaps in empty unstick tables and hands back the live ones, for a test to work on tables of its own; it gives
    /// them back with <see cref="RestoreMobUnsticks"/>.
    /// </summary>
    internal (Dictionary<EntityUid, (TimeSpan Since, int Count)> Unsticks, Dictionary<EntityUid, PathPoly> Sidesteps)
        IsolateMobUnsticks()
    {
        var live = (_mobUnsticks, _mobSidesteps);
        _mobUnsticks = new();
        _mobSidesteps = new();
        return live;
    }

    /// <summary>Puts back the tables <see cref="IsolateMobUnsticks"/> took (for tests).</summary>
    internal void RestoreMobUnsticks(
        (Dictionary<EntityUid, (TimeSpan Since, int Count)> Unsticks, Dictionary<EntityUid, PathPoly> Sidesteps) live)
    {
        _mobUnsticks = live.Unsticks;
        _mobSidesteps = live.Sidesteps;
    }

    /// <summary>Whether a mob's sidestep waypoint is still kept (for tests).</summary>
    internal bool HasMobSidestep(EntityUid uid)
    {
        return _mobSidesteps.ContainsKey(uid);
    }

    /// <summary>How many sidestep waypoints are kept (for tests).</summary>
    internal int MobSidestepCount => _mobSidesteps.Count;

    /// <summary>
    /// Whether a mob is still on its way to the tile it stepped aside to: until it reaches it, no new path is
    /// asked for, as one from where it stands would run back into the body it stepped round.
    /// </summary>
    private bool IsMobSidestepping(EntityUid uid, NPCSteeringComponent steering)
    {
        if (!_mobSidesteps.TryGetValue(uid, out var poly))
            return false;

        // A fight takes over its steering: the waypoint no longer holds its path back.
        if (steering.CurrentPath.Count > 0 && steering.CurrentPath.Peek() == poly
            && !HasComp<NPCRangedCombatComponent>(uid) && !HasComp<NPCMeleeCombatComponent>(uid))
            return true;

        _mobSidesteps.Remove(uid);
        return false;
    }

    /// <summary>Whether another mob stands at a spot; with <paramref name="alliesOnly"/>, an ally on its feet.</summary>
    private bool IsMobAt(EntityUid uid, EntityCoordinates coordinates, bool alliesOnly = false)
    {
        _mobUnstickMobs.Clear();
        _lookup.GetEntitiesInRange(coordinates, 0.6f, _mobUnstickMobs);
        foreach (var mob in _mobUnstickMobs)
        {
            if (mob.Owner != uid && (!alliesOnly || mob.Comp.CurrentState == MobState.Alive && _numob.IsAlly(uid, mob)))
                return true;
        }

        return false;
    }
}
