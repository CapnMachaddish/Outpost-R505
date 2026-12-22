using System.Diagnostics;
using Content.Server._NF.StationEvents.Components;
using Content.Server._WG.Performance;
using Content.Server.Shuttles.Components;
using Content.Shared.GameTicking.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using GameTick = Robust.Shared.Timing.GameTick;

namespace Content.Server._NF.StationEvents.Events;

/// <summary>
/// Brings an event's grids in over several ticks: each file is parsed on a worker, its hull loads on a map of its own on
/// one tick and moves to the sector on the next, and only then does the next grid start.
/// </summary>
public sealed partial class BluespaceErrorRule
{
    [Dependency] private IResourceManager _wgResources = default!;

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
        load.Reading ??= WGGridFileReader.ReadAsync(_wgResources, path);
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
        else if (load.Reading is { IsCompleted: true })
        {
            _wgLastStep = Timing.CurTick;
            WGLoadGrid(uid, load);
        }
    }

    /// <summary>Loads the first waiting grid, now parsed, on the event's own map. One that can't load is skipped.</summary>
    private void WGLoadGrid(EntityUid uid, WGBluespaceGridLoadComponent load)
    {
        var planned = load.Waiting.Peek();
        var reading = load.Reading!;
        load.Reading = null;

        if (load.Map is not { } map || TerminatingOrDeleted(map))
            load.Map = map = _map.CreateMap(out _);

        var start = Stopwatch.GetTimestamp();
        // Completed by now, so reading it doesn't wait.
        if (reading.IsCompletedSuccessfully
            && reading.GetAwaiter().GetResult() is { } data
            && WGGridFileReader.TryLoad(_loader, data, planned.Path, Comp<MapComponent>(map).MapId, out var grid))
        {
            load.Loaded = grid.Value.Owner;
            load.WorstLoadMs = Math.Max(load.WorstLoadMs, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            return;
        }

        Log.Error($"Error loading gridspawn for {ToPrettyString(uid)} / {planned.Path}: {reading.Exception?.InnerException}");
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
            load.Reading = WGGridFileReader.ReadAsync(_wgResources, next.Path);
            return;
        }

        Log.Info($"Brought in {load.Placed} grids for {ToPrettyString(uid)}: longest load {load.WorstLoadMs:0} ms, longest move {load.WorstMoveMs:0} ms.");
        RemComp(uid, load);
    }

    /// <summary>Deletes the event's map, with any hull left on it.</summary>
    private void WGOnLoadShutdown(Entity<WGBluespaceGridLoadComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Map is { } map && !TerminatingOrDeleted(map))
            QueueDel(map);
    }
}
