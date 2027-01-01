using System.Numerics;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Shuttles.Components;
using Prometheus;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.EntityCensus;

/// <summary>
/// Notes when a player was last near each grid, so a census can say how many entities stand on grids in space nobody
/// has been near for a while. Only reports: nothing is paused or deleted.
/// </summary>
public sealed partial class WGIdleGridSystem : EntitySystem
{
    /// <summary>How many minutes a grid has to be left alone to count, one figure each.</summary>
    public static readonly int[] Minutes = { 5, 15 };

    /// <summary>What an idle grid can be.</summary>
    private static readonly WGCensusKind[] Kinds =
    {
        WGCensusKind.PlayerShip, WGCensusKind.NpcShip, WGCensusKind.Station, WGCensusKind.Asteroid, WGCensusKind.OtherGrid,
    };

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(5);

    private static readonly Gauge EntityGauge = Metrics.CreateGauge(
        "wg_entities_idle",
        "Entities on grids in space no player has been near for this many minutes",
        new GaugeConfiguration { LabelNames = ["kind", "minutes"] });

    private static readonly Gauge GridGauge = Metrics.CreateGauge(
        "wg_grids_idle",
        "Grids in space no player has been near for this many minutes",
        new GaugeConfiguration { LabelNames = ["kind", "minutes"] });

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly System.Diagnostics.Stopwatch _watch = new();
    private readonly Dictionary<EntityUid, TimeSpan> _attended = new();
    private readonly List<MapCoordinates> _viewers = new();
    private List<Entity<MapGridComponent>> _found = new();
    private int _cursor;
    private TimeSpan _next;
    private float _budget;
    private float _range;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, WGEntityCensusCVars.BudgetMs, value => _budget = value, true);
        Subs.CVar(_cfg, WGEntityCensusCVars.IdleRange, value => _range = value, true);
        SubscribeLocalEvent<GridInitializeEvent>(OnGridInit);
        SubscribeLocalEvent<GridRemovalEvent>(OnGridRemoval);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <summary>A grid counts as attended when it is made.</summary>
    private void OnGridInit(GridInitializeEvent ev)
    {
        _attended[ev.EntityUid] = _timing.CurTime;
    }

    private void OnGridRemoval(GridRemovalEvent ev)
    {
        _attended.Remove(ev.EntityUid);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _attended.Clear();
        _viewers.Clear();
        _cursor = 0;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Runs while the census is off too, or turning it on would call every grid idle.
        if (_cursor >= _viewers.Count)
        {
            if (_timing.CurTime < _next)
                return;

            _next = _timing.CurTime + LookEvery;
            Look();
        }

        _watch.Restart();
        while (_cursor < _viewers.Count)
        {
            MarkNear(_viewers[_cursor++]);
            if (_watch.Elapsed.TotalMilliseconds >= _budget)
                return;
        }
    }

    /// <summary>Gathers where every player looks from, ghosts and cameras included, and marks the grids bodies are on.</summary>
    private void Look()
    {
        _viewers.Clear();
        _cursor = 0;
        foreach (var session in _players.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
                continue;

            if (session.AttachedEntity is { } body)
            {
                AddViewer(body);
                if (TryComp<EyeComponent>(body, out var eye) && eye.Target is { } target && target != body)
                    AddViewer(target);
            }

            foreach (var camera in session.ViewSubscriptions)
            {
                AddViewer(camera);
            }
        }

        // A disconnected player's body keeps only the grid it is on.
        var minds = AllEntityQuery<MindComponent>();
        while (minds.MoveNext(out _, out var mind))
        {
            if (mind.OwnedEntity is { } owned
                && !TerminatingOrDeleted(owned)
                && Transform(InVehicle(owned)).GridUid is { } grid)
                _attended[grid] = _timing.CurTime;
        }
    }

    private void AddViewer(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return;

        var at = _transform.GetMapCoordinates(InVehicle(uid));
        if (at.MapId != MapId.Nullspace)
            _viewers.Add(at);
    }

    /// <summary>The vehicle someone rides in the cabin of, which is on a map of its own, or else themselves.</summary>
    private EntityUid InVehicle(EntityUid uid)
    {
        return TryComp<VehicleInteriorOccupantComponent>(uid, out var occupant) && Exists(occupant.Vehicle)
            ? occupant.Vehicle
            : uid;
    }

    private void MarkNear(MapCoordinates viewer)
    {
        _found.Clear();
        var box = Box2.CenteredAround(viewer.Position, new Vector2(_range * 2f));
        _map.FindGridsIntersecting(viewer.MapId, box, ref _found, approx: true, includeMap: false);
        foreach (var grid in _found)
        {
            // The query is a square; only what comes within range of the viewer counts.
            var bounds = _transform.GetWorldMatrix(grid.Owner).TransformBox(grid.Comp.LocalAABB);
            if ((bounds.ClosestPoint(viewer.Position) - viewer.Position).LengthSquared() <= _range * _range)
                _attended[grid.Owner] = _timing.CurTime;
        }
    }

    /// <summary>Sets when a grid was last attended, for tests.</summary>
    internal void SetAttended(EntityUid grid, TimeSpan time)
    {
        _attended[grid] = time;
    }

    /// <summary>Adds up a finished census's idle grids, for the gauges and the log.</summary>
    public void Report(WGCensus census, bool log = true)
    {
        var grids = new int[Minutes.Length, (int) WGCensusKind.Count];
        foreach (var (grid, count) in census.GridCounts)
        {
            if (!census.GridKinds.TryGetValue(grid, out var kind)
                || !_attended.TryGetValue(grid, out var last)
                || !InSpace(grid))
                continue;

            for (var i = 0; i < Minutes.Length; i++)
            {
                if ((_timing.CurTime - last).TotalMinutes < Minutes[i])
                    continue;

                census.Idle[i, (int) kind] += count;
                grids[i, (int) kind]++;
            }
        }

        for (var i = 0; i < Minutes.Length; i++)
        {
            var line = new List<string>();
            foreach (var kind in Kinds)
            {
                var entities = census.Idle[i, (int) kind];
                var hulls = grids[i, (int) kind];
                EntityGauge.WithLabels(kind.ToString(), Minutes[i].ToString()).Set(entities);
                GridGauge.WithLabels(kind.ToString(), Minutes[i].ToString()).Set(hulls);
                line.Add($"{kind} {entities} on {hulls}");
            }

            if (log)
                Log.Info($"Idle grids, entities with no player near for {Minutes[i]} min: {string.Join(", ", line)}.");
        }
    }

    /// <summary>Whether a grid floats in space and runs: not a planet or on one, in FTL, a vehicle's cabin or paused.</summary>
    private bool InSpace(EntityUid grid)
    {
        if (TerminatingOrDeleted(grid) || Paused(grid))
            return false;

        return Transform(grid).MapUid is { } map
               && map != grid
               && Transform(grid).ParentUid == map
               && !HasComp<MapGridComponent>(map)
               && !HasComp<FTLMapComponent>(map)
               && !HasComp<VehicleInteriorLinkComponent>(map);
    }
}
