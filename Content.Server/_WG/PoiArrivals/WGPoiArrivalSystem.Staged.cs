using System.Diagnostics;
using System.Numerics;
using Content.Server._WG.Performance;
using Content.Server.GameTicking;
using Robust.Shared.Map;

namespace Content.Server._WG.PoiArrivals;

/// <summary>
/// An arrival that is due, in steps: its grid is built a little a tick, then put on the holding map, set up as a station
/// and jumped, a tick each. Until the jump it stays on the holding map, which nobody can reach.
/// </summary>
public sealed partial class WGPoiArrivalSystem
{
    [Dependency] private WGGridDeleteSystem _gridDeletes = default!;
    [Dependency] private WGGridLoadSystem _gridLoads = default!;

    private Staged? _staged;

    /// <summary>For tests: the grid loaded for the arrival in progress, until it jumps.</summary>
    internal EntityUid? StagedGrid => _staged?.Grid;

    private sealed class Staged(string id, Pending entry, WGGridLoad load)
    {
        public readonly string Id = id;
        public readonly Pending Entry = entry;
        public readonly WGGridLoad Load = load;
        public EntityUid Holding;
        public EntityUid? Grid;

        /// <summary>Where it jumps to, once it is a station.</summary>
        public EntityCoordinates? Target;

        public double SetUpMs;
    }

    /// <summary>Starts bringing in a held-back point of interest. It stays pending, and can be forced in, until its grid loads.</summary>
    internal void BeginArrival(string id)
    {
        if (_staged == null && _pending.TryGetValue(id, out var entry))
            _staged = new Staged(id, entry, _gridLoads.Begin(entry.Poi.GridPath));
    }

    private void StepArrival(Staged staged)
    {
        if (staged.Grid is not { } grid)
        {
            // Forced in by an admin meanwhile, or the shift ended first.
            if (!_pending.ContainsKey(staged.Id) || _ticker.RunLevel == GameRunLevel.PostRound)
            {
                _staged = null;
                if (staged.Load.Grid is { } unwanted)
                    _gridDeletes.TryQueueDel(unwanted);
                _gridLoads.Abort(staged.Load);
            }
            else if (staged.Load.Finished)
            {
                HoldStaged(staged);
            }

            return;
        }

        if (TerminatingOrDeleted(grid) || !_map.TryGetMap(staged.Entry.Sector, out var sector))
        {
            Log.Error($"{staged.Id} or its sector map was deleted before it could jump in.");
            QueueDel(staged.Holding);
            _staged = null;
            return;
        }

        var start = Stopwatch.GetTimestamp();
        if (staged.Target is not { } target)
        {
            var destination = _poi.WgSetUpArrival(grid, staged.Entry.Poi);
            MarkArriving(grid, staged.Holding, staged.Entry);
            staged.Target = new EntityCoordinates(sector.Value, destination);
            staged.SetUpMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            return;
        }

        _staged = null;
        Jump(staged.Id, grid, target);
        Log.Info($"{staged.Id} is on its way: load {staged.Load.SpentMs:0} ms over {staged.Load.Ticks} ticks, set-up {staged.SetUpMs:0} ms, jump {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms.");
    }

    /// <summary>Puts a grid that is built on the holding map it jumps from.</summary>
    private void HoldStaged(Staged staged)
    {
        _pending.Remove(staged.Id);
        staged.Holding = _map.CreateMap(out _);
        if (staged.Load.Grid is not { } grid
            || !_gridLoads.Place(staged.Load, new EntityCoordinates(staged.Holding, Vector2.Zero), _random.NextAngle()))
        {
            Log.Error($"{staged.Id} failed to load for its arrival.");
            _gridLoads.Abort(staged.Load);
            QueueDel(staged.Holding);
            _staged = null;
            return;
        }

        staged.Grid = grid;
    }
}
