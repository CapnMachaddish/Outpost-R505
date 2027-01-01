using System.Diagnostics;
using System.Numerics;
using Content.Server._NF.StationEvents.Components;
using Content.Server._WG.Performance;
using Content.Server.Shuttles.Components;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Map;
using GameTick = Robust.Shared.Timing.GameTick;

namespace Content.Server._NF.StationEvents.Events;

/// <summary>
/// Brings an event's grids in over several ticks: each hull loads a little a tick on a map of its own, moves to the
/// sector once it is whole, and only then does the next grid start.
/// </summary>
public sealed partial class BluespaceErrorRule
{
    [Dependency] private WGGridLoadSystem _wgGridLoad = default!;

    private GameTick _wgLastStep;

    /// <summary>Picks a grid of the group and queues it, or logs that the group has none.</summary>
    private void WGPlanGrid(EntityUid uid, EntityCoordinates target, BluespaceGridSpawnGroup group, int i)
    {
        if (group.Paths.Count == 0)
        {
            Log.Error("Found no paths for GridSpawn");
            return;
        }

        // Enforce randomness with some round-robin-ish behaviour
        var index = _random.Next(group.Paths.Count - i % group.Paths.Count);
        var path = group.Paths[index];
        // Move selected item to the end of the list
        group.Paths.RemoveAt(index);
        group.Paths.Add(path);

        var load = EnsureComp<WGBluespaceGridLoadComponent>(uid);
        load.Waiting.Enqueue(new WGBluespaceGridLoadComponent.Planned(group, path, target));
        load.Loading ??= _wgGridLoad.Begin(path);
    }

    protected override void ActiveTick(EntityUid uid, BluespaceErrorRuleComponent component, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        // One step a tick, however many events are bringing grids in.
        if (_wgLastStep == Timing.CurTick || !TryComp<WGBluespaceGridLoadComponent>(uid, out var load))
            return;

        if (load.Loaded is { } hull)
        {
            _wgLastStep = Timing.CurTick;
            WGPlaceGrid(uid, component, load, hull);
        }
        else if (load.Loading is { Finished: true })
        {
            _wgLastStep = Timing.CurTick;
            WGLoadGrid(uid, load);
        }
    }

    /// <summary>Puts the first waiting grid, now loaded, on the event's own map. One that couldn't load is skipped.</summary>
    private void WGLoadGrid(EntityUid uid, WGBluespaceGridLoadComponent load)
    {
        var planned = load.Waiting.Peek();
        var loading = load.Loading!;
        load.Loading = null;

        if (load.Map is not { } map || TerminatingOrDeleted(map))
            load.Map = map = _map.CreateMap(out _);

        load.WorstLoadMs = Math.Max(load.WorstLoadMs, loading.WorstMs);
        if (loading.Grid is { } hull && _wgGridLoad.Place(loading, new EntityCoordinates(map, Vector2.Zero)))
        {
            load.Loaded = hull;
            return;
        }

        _wgGridLoad.Abort(loading);
        Log.Error($"Error loading gridspawn for {ToPrettyString(uid)} / {planned.Path}");
        WGNextGrid(uid, load);
    }

    /// <summary>Moves the loaded grid to its place in the sector and sets it up, both within the tick.</summary>
    private void WGPlaceGrid(EntityUid uid, BluespaceErrorRuleComponent component, WGBluespaceGridLoadComponent load, EntityUid hull)
    {
        var planned = load.Waiting.Peek();
        load.Loaded = null;

        // The hull can be gone only if someone deleted it on its map, and the sector only if the round is ending.
        if (!TerminatingOrDeleted(hull) && !TerminatingOrDeleted(planned.Target.EntityId))
        {
            var start = Stopwatch.GetTimestamp();
            // One that can't move is deleted with the event's map.
            if (HasComp<ShuttleComponent>(hull))
                _shuttle.TryFTLProximity(hull, planned.Target);

            if (planned.Group.NameGrid)
                _metadata.SetEntityName(hull, planned.Path.FilenameWithoutExtension);

            WGSetUpGrid(uid, component, planned.Group, hull);
            load.Placed++;
            load.WorstMoveMs = Math.Max(load.WorstMoveMs, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        WGNextGrid(uid, load);
    }

    /// <summary>Starts reading the next grid's file, or finishes once there is none.</summary>
    private void WGNextGrid(EntityUid uid, WGBluespaceGridLoadComponent load)
    {
        load.Waiting.Dequeue();
        if (load.Waiting.TryPeek(out var next))
        {
            load.Loading = _wgGridLoad.Begin(next.Path);
            return;
        }

        Log.Info($"Brought in {load.Placed} grids for {ToPrettyString(uid)}: longest load tick {load.WorstLoadMs:0} ms, longest move {load.WorstMoveMs:0} ms.");
        RemComp(uid, load);
    }

    /// <summary>Deletes the event's map, with any hull left on it, and gives up a load still running.</summary>
    private void WGOnLoadShutdown(Entity<WGBluespaceGridLoadComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Loading is { } loading)
            _wgGridLoad.Abort(loading);

        if (ent.Comp.Map is { } map && !TerminatingOrDeleted(map))
            QueueDel(map);
    }
}
