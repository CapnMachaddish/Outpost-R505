using Content.Server._WG.EngineCompat;
using Content.Server._WG.GroundCover;
using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Robust.Server.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Liquids;

public sealed partial class WGBasinSystem
{
    [Dependency] private WGGroundCoverSystem _weather = default!;
    [Dependency] private WGGridSplitOriginSystem _splits = default!;
    [Dependency] private IGameTiming _time = default!;
    private readonly List<Vector2i> _rainBeds = new();
    private readonly Dictionary<WGBasin, int> _rainArea = new();
    private TimeSpan _environmentAt;

    private void InitializeWeather()
    {
        SubscribeLocalEvent<TileChangedEvent>(OnBed);
        SubscribeLocalEvent<WGBasinGridComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<PostGridSplitEvent>(OnSplit);
    }

    private void OnShutdown(Entity<WGBasinGridComponent> ent, ref ComponentShutdown ev)
    {
        _rebuild.Remove(ent);
        foreach (var basin in new HashSet<WGBasin>(ent.Comp.Cells.Values))
        {
            if (!TerminatingOrDeleted(basin.Holder))
                QueueDel(basin.Holder);
        }
    }

    private void OnBed(ref TileChangedEvent ev)
    {
        var uid = ev.Entity.Owner;
        if (TerminatingOrDeleted(uid))
            return;
        TryComp<WGBasinGridComponent>(uid, out var state);
        foreach (var change in ev.Changes)
        {
            if (state is { Breaches.Count: > 0 } && !change.NewTile.IsEmpty && !_turf.IsSpace(change.NewTile))
                state.Breaches.Remove(change.GridIndices);
            if (_turf.GetContentTileDefinition(change.NewTile).WGBasinDepth > 0)
            {
                state ??= EnsureComp<WGBasinGridComponent>(uid);
                state.Beds.Add(change.GridIndices);
            }
            else
                state?.Beds.Remove(change.GridIndices);
        }
    }

    /// <summary>Share a coarse update interval between pools exchanging heat and exposed beds collecting rain.</summary>
    private void UpdateEnvironment()
    {
        if (_time.CurTime < _environmentAt)
            return;
        _environmentAt = _time.CurTime + ClimateInterval;
        var grids = EntityQueryEnumerator<WGBasinGridComponent, MapGridComponent>();
        while (grids.MoveNext(out var uid, out var state, out var grid))
        {
            if (state.Beds.Count == 0 || Transform(uid).MapUid is not { } map || _rebuild.Contains(uid))
                continue;
            if (state.Cells.Count > 0)
                ExchangeHeat((uid, grid), state, map, _time.CurTime);
            var rain = _weather.GetPrecipitation(map).Rain;
            if (rain <= 0)
                continue;
            CollectRain((uid, grid), state, rain);
        }
    }

    /// <summary>Batch all exposed cells of one connected bed into one chemical update.</summary>
    public void CollectRain(Entity<MapGridComponent> grid, WGBasinGridComponent state, float intensity)
    {
        // Discover can add beds while the first rain fills a dry pool.
        _rainBeds.AddRange(state.Beds);
        foreach (var cell in _rainBeds)
        {
            state.Cells.TryGetValue(cell, out var basin);
            if (basin != null && basin.Mix.Volume >= basin.Capacity ||
                Bed(grid, cell) <= 0 || !_weather.IsOpen(grid, cell))
                continue;
            basin ??= Discover(grid, state, cell);
            _rainArea[basin] = _rainArea.GetValueOrDefault(basin) + 1;
        }
        _rainBeds.Clear();

        foreach (var (basin, area) in _rainArea)
        {
            var volume = FixedPoint2.Min(basin.Capacity - basin.Mix.Volume, FixedPoint2.New(area * intensity * ClimateSeconds));
            if (volume <= 0 && basin.Mix.Volume > 0)
                continue;
            if (volume > 0)
                _solutions.ForceAddSolution(basin.Holder, new Solution("Water", volume));
            Settle(grid, state, basin);
        }
        _rainArea.Clear();
    }

    /// <summary>Transfer the detached columns before normal tile-change reconciliation displaces their share.</summary>
    private void OnSplit(ref PostGridSplitEvent args)
    {
        if (!TryComp<WGBasinGridComponent>(args.OldGrid, out var old) || old.Cells.Count == 0 ||
            !TryComp<MapGridComponent>(args.Grid, out var part))
            return;
        var origin = _splits.SplitOffset(args.OldGrid, args.Grid);
        var moved = new Dictionary<WGBasin, List<Vector2i>>();
        foreach (var tile in _map.GetAllTiles(args.Grid, part))
        {
            var cell = tile.GridIndices;
            if (!old.Cells.TryGetValue(cell + origin, out var source) || Bed((args.Grid, part), cell) <= 0)
                continue;
            if (!moved.TryGetValue(source, out var cells))
                moved[source] = cells = new List<Vector2i>();
            cells.Add(cell);
        }

        if (moved.Count == 0)
            return;

        var target = EnsureComp<WGBasinGridComponent>(args.Grid);
        var changed = new HashSet<WGBasin>();
        var shares = new Dictionary<WGBasin, double>();
        TryComp<MapGridComponent>(args.OldGrid, out var grid);
        foreach (var (basin, cells) in moved)
        {
            shares.Clear();
            var levelMm = 1000d * basin.Level.Surface(basin.Mix.Volume);
            foreach (var cell in cells)
            {
                var oldCell = cell + origin;
                var depth = basin.Beds[oldCell];
                AddShare((args.Grid, part), target, cell, depth + levelMm, shares);
                basin.Beds.Remove(oldCell);
                basin.Level.Remove(depth);
                old.Cells.Remove(oldCell);
                old.Beds.Remove(oldCell);
                if (grid != null)
                    _flood.SetBedColumn((args.OldGrid, grid), oldCell, default);
            }

            // Round once per destination, preserving the last fraction when the entire bed moves.
            var left = shares.Count;
            foreach (var (dest, share) in shares)
            {
                changed.Add(dest);
                var amount = --left == 0 && basin.Beds.Count == 0
                    ? basin.Mix.Volume
                    : FixedPoint2.Min(basin.Mix.Volume, FixedPoint2.FromCents((int) Math.Round(100d * share)));
                dest.Frozen |= basin.Frozen;
                if (amount > 0)
                    dest.Mix.AddSolution(basin.Mix.SplitSolution(amount), _proto);
            }
            old.DirtyBasins.Add(basin);
            _rebuild.Add(args.OldGrid);
        }
        SettleTransfers((args.Grid, part), target, changed);
    }
}
