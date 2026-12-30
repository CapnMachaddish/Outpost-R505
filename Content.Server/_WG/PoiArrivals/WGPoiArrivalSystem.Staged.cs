using System.Diagnostics;
using System.Threading.Tasks;
using Content.Server._WG.Performance;
using Content.Server.GameTicking;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.Server._WG.PoiArrivals;

/// <summary>
/// An arrival that is due, one step a tick: its file is parsed on a worker, then the grid loads on the holding map, is
/// set up as a station, and jumps. Until the jump it stays on the holding map, which nobody can reach.
/// </summary>
public sealed partial class WGPoiArrivalSystem
{
    [Dependency] private IResourceManager _resources = default!;

    private Staged? _staged;

    /// <summary>For tests: the grid loaded for the arrival in progress, until it jumps.</summary>
    internal EntityUid? StagedGrid => _staged?.Grid;

    private sealed class Staged(string id, Pending entry, Task<MappingDataNode?> reading)
    {
        public readonly string Id = id;
        public readonly Pending Entry = entry;
        public readonly Task<MappingDataNode?> Reading = reading;
        public EntityUid Holding;
        public EntityUid? Grid;

        /// <summary>Where it jumps to, once it is a station.</summary>
        public EntityCoordinates? Target;

        public double LoadMs;
        public double SetUpMs;
    }

    /// <summary>Starts bringing in a held-back point of interest. It stays pending, and can be forced in, until its grid loads.</summary>
    internal void BeginArrival(string id)
    {
        if (_staged == null && _pending.TryGetValue(id, out var entry))
            _staged = new Staged(id, entry, WGGridFileReader.ReadAsync(_resources, entry.Poi.GridPath));
    }

    private void StepArrival(Staged staged)
    {
        if (staged.Grid is not { } grid)
        {
            // Forced in by an admin meanwhile, or the shift ended first.
            if (!_pending.ContainsKey(staged.Id) || _ticker.RunLevel == GameRunLevel.PostRound)
                _staged = null;
            else if (staged.Reading.IsCompleted)
                LoadStaged(staged);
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
        Log.Info($"{staged.Id} is on its way: load {staged.LoadMs:0} ms, set-up {staged.SetUpMs:0} ms, jump {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms.");
    }

    private void LoadStaged(Staged staged)
    {
        _pending.Remove(staged.Id);
        var start = Stopwatch.GetTimestamp();
        staged.Holding = _map.CreateMap(out var holdingId);

        // Completed by now, so reading it doesn't wait.
        if (!staged.Reading.IsCompletedSuccessfully
            || staged.Reading.GetAwaiter().GetResult() is not { } data
            || !_poi.WgLoadArrival(holdingId, staged.Entry.Poi, data, out var grid))
        {
            Log.Error($"{staged.Id} failed to load for its arrival: {staged.Reading.Exception?.InnerException}");
            QueueDel(staged.Holding);
            _staged = null;
            return;
        }

        staged.Grid = grid;
        staged.LoadMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
}
