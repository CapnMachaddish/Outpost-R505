using System.Numerics;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.Planets.Hop;
using Content.Server._WG.ShipShields;
using Content.Server.Shuttles.Events;
using Content.Shared._WG.Explosion;
using Content.Shared.CCVar;
using Robust.Server.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.ColdStorage;

/// <summary>Wakes a grid in stasis for what happens to it that attendance can't see: a split, a player taking a body, an attack.</summary>
public sealed partial class WGGridStasisSystem
{
    /// <summary>How long a grid that was shot, rammed or blown up stays awake.</summary>
    private static readonly TimeSpan AttackHold = TimeSpan.FromSeconds(120);

    /// <summary>How long a jump's exit counts as attended at the least.</summary>
    private static readonly TimeSpan ArrivalNotice = TimeSpan.FromSeconds(90);

    /// <summary>Subscribes to what wakes a grid besides its viewers: jumps, splits, resumed maps, players taking bodies and attacks.</summary>
    private void InitializeWakes()
    {
        SubscribeLocalEvent<GridSplitEvent>(OnGridSplit);
        SubscribeLocalEvent<MapComponent, EntityUnpausedEvent>(OnMapUnpaused);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<ExplosionShockwaveEvent>(OnShockwave);
        SubscribeLocalEvent<WGCrewHullHitEvent>(OnHullHit);
        SubscribeLocalEvent<WGShipShieldAttackedEvent>(OnShieldAttacked);
        SubscribeLocalEvent<WGShipCollisionEvent>(OnShipCollision);
        SubscribeLocalEvent<FTLStartedEvent>(OnFtlStarted);
        SubscribeLocalEvent<WGPlanetHopStartedEvent>(OnHopStarted);
    }

    /// <summary>A jump wakes the grids about its exit before the ship lands; the jumper itself is kept awake by its FTL component.</summary>
    private void OnFtlStarted(ref FTLStartedEvent args)
    {
        if (!_enabled)
            return;

        NoteArrival(args.TargetCoordinates, NoticeOf(args.Entity));
    }

    /// <summary>How long the exit of a jump just begun counts as attended: the trip, its arrival phase and a while after.</summary>
    public TimeSpan NoticeOf(EntityUid ship)
    {
        var notice = ArrivalNotice + TimeSpan.FromSeconds(MathF.Max(0f, _cfg.GetCVar(CCVars.FTLArrivalTime)));
        if (_ftlQuery.TryComp(ship, out var ftl) && ftl.StateTime.End > _timing.CurTime)
            notice += ftl.StateTime.End - _timing.CurTime;

        return notice;
    }

    /// <summary>Resuming a map unpauses everything on it, so what its sleeping grids paused is awake, whatever their records say.</summary>
    private void OnMapUnpaused(Entity<MapComponent> ent, ref EntityUnpausedEvent args)
    {
        foreach (var rec in _grids.Values)
        {
            if (rec.State != WGGridStasisState.Awake && rec.Map == ent.Owner)
                rec.ResumedAt ??= _timing.CurTime;
        }
    }

    private void OnHopStarted(ref WGPlanetHopStartedEvent args)
    {
        if (_enabled)
            NoteArrival(args.Target, ArrivalNotice);
    }

    /// <summary>The pieces of a split grid take the children it paused, which only its own record can wake.</summary>
    private void OnGridSplit(ref GridSplitEvent args)
    {
        // Asked with stasis off too, while it still drains.
        if (_grids.TryGetValue(args.Grid, out var rec) && rec.State != WGGridStasisState.Awake)
            Wake(args.Grid);
    }

    /// <summary>Wakes a body its player takes at once, and queues the rest of its grid ahead of the budget.</summary>
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (!_enabled || !_xformQuery.TryComp(args.Entity, out var xform) || xform.GridUid is not { } grid)
            return;

        // The body answers its player at once; the rest of the grid follows over the next ticks.
        if (_grids.TryGetValue(grid, out var rec) && rec.State != WGGridStasisState.Awake && !OnPausedMap(rec))
            _stash.WakeEntity(args.Entity);

        WakeSoon(grid, DefaultHold, "player");
    }

    /// <summary>A blast wakes the grids near its epicentre; a silent one raises no shockwave and is not covered.</summary>
    private void OnShockwave(ref ExplosionShockwaveEvent args)
    {
        if (!_enabled || args.Epicenter.MapId == MapId.Nullspace)
            return;

        var radius = args.Iterations + 2f;
        _found.Clear();
        _map.FindGridsIntersecting(args.Epicenter.MapId, Box2.CenteredAround(args.Epicenter.Position, new Vector2(radius * 2f)),
            ref _found, approx: true, includeMap: false);
        foreach (var grid in _found)
        {
            WakeSoon(grid.Owner, AttackHold, "attack");
        }

        _found.Clear();
    }

    private void OnHullHit(ref WGCrewHullHitEvent args)
    {
        WakeSoon(args.Grid, AttackHold, "attack");
    }

    private void OnShieldAttacked(ref WGShipShieldAttackedEvent args)
    {
        WakeSoon(args.Grid, AttackHold, "attack");
    }

    private void OnShipCollision(ref WGShipCollisionEvent args)
    {
        WakeSoon(args.Grid, AttackHold, "attack");
        WakeSoon(args.Other, AttackHold, "attack");
    }

    /// <summary>Keeps a grid awake for a while; one that isn't starts waking at once, but over ticks, so a shot at a station is no stall.</summary>
    private void WakeSoon(EntityUid grid, TimeSpan hold, string reason)
    {
        if (!_enabled)
            return;

        Hold(grid, hold);
        if (!_grids.TryGetValue(grid, out var rec))
            return;

        switch (rec.State)
        {
            case WGGridStasisState.Pausing:
            case WGGridStasisState.Paused:
                BeginWaking(rec, true, reason);
                break;
            case WGGridStasisState.Waking:
                rec.Urgent = true;
                break;
        }
    }

    /// <summary>With stasis off, drops the pins and holds of deleted grids, which nothing else would.</summary>
    private void PruneIdle()
    {
        var now = _timing.CurTime;
        if (now < _nextRegistry)
            return;

        _nextRegistry = now + RegistryEvery;
        if (_pins.Count == 0 && _holds.Count == 0)
            return;

        _gone.Clear();
        foreach (var grid in _pins.Keys)
        {
            if (TerminatingOrDeleted(grid))
                _gone.Add(grid);
        }

        foreach (var grid in _holds.Keys)
        {
            if (TerminatingOrDeleted(grid))
                _gone.Add(grid);
        }

        foreach (var grid in _gone)
        {
            _pins.Remove(grid);
            _holds.Remove(grid);
        }

        _gone.Clear();
    }
}
