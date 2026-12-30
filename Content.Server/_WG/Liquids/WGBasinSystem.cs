using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Maps;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Liquids;

/// <summary>One mapper marker fills the connected bed once, after its walls have initialized.</summary>
[RegisterComponent]
public sealed partial class WGBasinFillComponent : Component
{
    /// <summary>Reagent prototype to fill the pool with on map initialization.</summary>
    [DataField] public ProtoId<ReagentPrototype> Reagent = "Water";

    /// <summary>Share of the total capacity to fill, from zero to one.</summary>
    [DataField] public float Fraction = 1f;
}

/// <summary>Connected beds with a single reaction location per filled basin.</summary>
[RegisterComponent]
public sealed partial class WGBasinGridComponent : Component
{
    internal readonly HashSet<WGBasin> DirtyBasins = new();
    internal readonly HashSet<Vector2i> Beds = new();
    internal readonly HashSet<Vector2i> Breaches = new();
    internal readonly Dictionary<Vector2i, WGBasin> Cells = new();
}

/// <summary>Bed depths in millimetres and the shared mixture.</summary>
internal sealed class WGBasin
{
    public readonly Dictionary<Vector2i, int> Beds = new();
    public Entity<SolutionComponent> Holder;
    public FixedPoint2 Capacity;
    public readonly WGBasinLevel Level = new();
    public bool Contaminated;
    public bool Frozen;
    public TimeSpan NextClimate;
    public Solution Mix => Holder.Comp.Solution;
}

/// <summary>Finite transfers conserve the mixture and leave ordinary spills to the puddle system.</summary>
public sealed partial class WGBasinSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _air = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SharedPopupSystem _popups = default!;
    [Dependency] private WGLiquidSystem _water = default!;
    internal long SettledCells;
    [Dependency] private WGFloodSystem _flood = default!;
    [Dependency] private PuddleSystem _puddles = default!;

    private static readonly Vector2i[] Neighbours = { Vector2i.Up, Vector2i.Right, Vector2i.Down, Vector2i.Left };
    private readonly Queue<Entity<WGBasinFillComponent>> _fills = new();
    private readonly Queue<Vector2i> _pendingBeds = new();
    private readonly HashSet<EntityUid> _rebuild = new();
    private readonly List<(EntityUid Grid, WGBasin Basin)> _updates = new();
    private readonly HashSet<(EntityUid Grid, WGBasin Basin)> _levels = new();

    /// <summary>Grids waiting for bed changes to settle.</summary>
    public int Pending => _rebuild.Count;

    public override void Initialize()
    {
        base.Initialize();
        InitializeWeather();
        SubscribeLocalEvent<WGBasinFillComponent, MapInitEvent>((Entity<WGBasinFillComponent> ent, ref MapInitEvent _) => _fills.Enqueue(ent));
        SubscribeLocalEvent<AirtightChanged>(OnSeal);
        SubscribeLocalEvent<WGBasinTransferEvent>(OnTransfer);
        SubscribeLocalEvent<WGBasinGridComponent, TileChangedEvent>(OnTiles);
    }

    /// <summary>Read the contents without materialising a dry basin.</summary>
    public Solution? Contents(EntityUid grid, Vector2i at)
    {
        return TryComp<WGBasinGridComponent>(grid, out var state) && state.Cells.TryGetValue(at, out var basin)
            ? basin.Mix : null;
    }

    private int Bed(Entity<MapGridComponent> grid, Vector2i at)
    {
        if (!_map.TryGetTile(grid.Comp, at, out var tile))
            return 0;
        var depth = _turf.GetContentTileDefinition(tile).WGBasinDepth;
        return depth > 0 && !_air.IsTileAirBlocked(grid, at, mapGridComp: grid.Comp) ? depth : 0;
    }

    /// <summary>Discover a connected depression only on first fill or when its footprint changes.</summary>
    private WGBasin Discover(Entity<MapGridComponent> grid, WGBasinGridComponent state, Vector2i start)
    {
        var basin = new WGBasin { NextClimate = _time.CurTime + ClimateInterval };
        _pendingBeds.Enqueue(start);
        while (_pendingBeds.TryDequeue(out var at))
        {
            if (state.Cells.ContainsKey(at))
                continue;
            var depth = Bed(grid, at);
            if (depth <= 0)
                continue;

            state.Cells.Add(at, basin);
            state.Beds.Add(at);
            basin.Beds.Add(at, depth);
            basin.Level.Add(depth);
            basin.Capacity += FixedPoint2.New(depth);
            foreach (var dir in Neighbours)
                _pendingBeds.Enqueue(at + dir);
        }

        var holder = SpawnAttachedTo(null, _map.GridTileToLocal(grid, grid.Comp, start));
        basin.Holder = (holder, AddComp<SolutionComponent>(holder));
        basin.Mix.MaxVolume = FixedPoint2.MaxValue;
        return basin;
    }

    /// <summary>Consume a spill on a recessed floor. Only the excess crosses the rim.</summary>
    public bool TryPour(TileRef tile, Solution input) => input.Volume > 0 && Fill(tile, input, null);

    private bool Fill(TileRef tile, Solution input, WGBasinFillComponent? marker)
    {
        if (_turf.GetContentTileDefinition(tile).WGBasinDepth <= 0 ||
            !TryComp<MapGridComponent>(tile.GridUid, out var map))
            return false;

        var grid = new Entity<MapGridComponent>(tile.GridUid, map);
        var state = EnsureComp<WGBasinGridComponent>(grid);
        if (_rebuild.Remove(grid))
            Rebuild(grid, state);
        if (!state.Cells.TryGetValue(tile.GridIndices, out var basin))
        {
            if (Bed(grid, tile.GridIndices) <= 0)
                return false;
            basin = Discover(grid, state, tile.GridIndices);
        }

        var filled = basin.Mix.Volume > 0;
        if (marker != null)
        {
            if (filled)
                return false;
            input.AddReagent(marker.Reagent, basin.Capacity * Math.Min(marker.Fraction, 1f));
        }

        _solutions.ForceAddSolution(basin.Holder, input);
        Settle(grid, state, basin, batch: filled);
        return true;
    }

    /// <summary>Withdraw at any wet point in the basin, capped by what is actually there.</summary>
    public Solution? Draw(EntityUid uid, Vector2i at, FixedPoint2 amount)
    {
        if (amount <= 0 || !TryComp<WGBasinGridComponent>(uid, out var state) ||
            !TryComp<MapGridComponent>(uid, out var grid))
            return null;

        if (_rebuild.Remove(uid))
            Rebuild((uid, grid), state);
        if (!state.Cells.TryGetValue(at, out var basin) || basin.Frozen ||
            !TryComp<WGLiquidSurfaceComponent>(uid, out var surface) ||
            surface.Columns.GetValueOrDefault(at).Flood)
            return null;

        var available = basin.Level.AvailableAbove(basin.Beds[at], basin.Mix.Volume);
        if (available <= 0)
            return null;

        var portion = _solutions.SplitSolution(basin.Holder, FixedPoint2.Min(amount, available));
        Settle((uid, grid), state, basin, batch: true);
        return portion;
    }

    /// <summary>Draw from the grid directly under a pump or drain.</summary>
    public Solution? DrawUnder(EntityUid uid, FixedPoint2 amount)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid ||
            !HasComp<WGBasinGridComponent>(grid) && !HasComp<WGFloodComponent>(grid) ||
            !TryComp<MapGridComponent>(grid, out var map))
            return null;
        var at = _map.TileIndicesFor(grid, map, xform.Coordinates);
        return Draw(grid, at, amount) ?? _flood.Pump(grid, at, amount);
    }

    private void OnTransfer(ref WGBasinTransferEvent args)
    {
        var vessel = args.Vessel;
        if (_turf.GetContentTileDefinition(args.Tile).WGBasinDepth <= 0 || _openable.IsClosed(vessel) ||
            !_solutions.TryGetRefillableSolution((vessel.Owner, vessel.Comp, null), out var target, out var contents))
            return;

        var at = args.Tile.GridIndices;
        var grid = args.Tile.GridUid;
        args.Handled = true;
        if (contents.Volume > 0 && !vessel.Comp.PreventTransferOut &&
            TryComp<SpillableComponent>(vessel, out var spillable) && spillable.SolutionName == vessel.Comp.Solution)
        {
            var poured = _solutions.SplitSolution(target.Value, contents.Volume);
            var quantity = poured.Volume;
            _puddles.TrySpillAt(args.Tile, poured, out _);
            _popups.PopupEntity(Loc.GetString("wg-liquids-poured", ("amount", quantity)), args.User, args.User);
            return;
        }

        var amount = FixedPoint2.Min(contents.AvailableVolume, vessel.Comp.MaxRefill ?? contents.AvailableVolume);
        if (Draw(grid, at, amount) is not { } sample)
        {
            var frozen = TryComp<WGLiquidSurfaceComponent>(grid, out var surface) && surface.Columns.GetValueOrDefault(at).Frozen;
            _popups.PopupEntity(Loc.GetString(frozen ? "wg-liquids-frozen" : "wg-liquids-empty"), args.User, args.User);
            return;
        }
        _solutions.ForceAddSolution(target.Value, sample);
        _popups.PopupEntity(Loc.GetString("tile-reagent-fill", ("container", vessel.Owner), ("amount", sample.Volume)), args.User, args.User);
    }

    /// <summary>Update visible columns after reactions. A completely empty basin owns no entities.</summary>
    private void Settle(Entity<MapGridComponent> grid, WGBasinGridComponent state, WGBasin basin, bool batch = false)
    {
        if (basin.Mix.Volume > basin.Capacity)
        {
            var overflow = basin.Mix.SplitSolution(basin.Mix.Volume - basin.Capacity);
            Dirty(basin.Holder);
            SpillAtRim(grid, basin, overflow);
        }
        // Transfers use the live solution. Settle large pools once per tick.
        if (batch && basin.Beds.Count > 16 && basin.Mix.Volume > 0)
        {
            _levels.Add((grid.Owner, basin));
            return;
        }
        _levels.Remove((grid.Owner, basin));
        basin.Frozen = IsFrozen(basin);
        var level = basin.Level.Surface(basin.Mix.Volume);
        // SetColumn already wakes movers at immersion thresholds. A same-colour contaminant
        // needs a first contact too. Subsequent exposures sample the live mixture.
        var contaminated = basin.Mix.Volume > basin.Mix.GetTotalPrototypeQuantity("Water");
        var changed = contaminated != basin.Contaminated;
        basin.Contaminated = contaminated;
        var tint = basin.Mix.Volume > 0 ? basin.Mix.GetColor(_proto).WithAlpha(1f) : Color.Transparent;
        SettledCells += basin.Beds.Count;
        foreach (var (cell, bed) in basin.Beds)
        {
            var depth = (float) Math.Max(0, bed / 1000d + level);
            var column = basin.Mix.Volume <= 0 || depth <= 0 ? default : new WGLiquidColumn(depth, (float) level, tint, false, basin.Frozen);
            _flood.SetBedColumn(grid, cell, column);
            if (changed && depth > 0)
                _water.RefreshTile(grid, cell);
            if (basin.Mix.Volume == 0)
                state.Cells.Remove(cell);
        }

        if (basin.Mix.Volume == 0)
            QueueDel(basin.Holder);
    }

    private void SpillAtRim(Entity<MapGridComponent> grid, WGBasin basin, Solution overflow)
    {
        var exposed = false;
        foreach (var cell in basin.Beds.Keys)
        foreach (var dir in Neighbours)
        {
            var at = cell + dir;
            if (basin.Beds.ContainsKey(at))
                continue;
            if (!_map.TryGetTileRef(grid, grid.Comp, at, out var tile) || tile.Tile.IsEmpty || _turf.IsSpace(tile))
            {
                exposed = true;
                continue;
            }
            if (_turf.GetContentTileDefinition(tile).WGBasinDepth > 0 ||
                _air.IsTileAirBlocked(grid, at, mapGridComp: grid.Comp))
                continue;
            SpillExcess(tile, overflow);
            return;
        }
        // Retain back pressure against a sealed rim until an outlet opens.
        if (!exposed)
            _solutions.ForceAddSolution(basin.Holder, overflow);
    }

    /// <summary>Ordinary spills cap at 1,000 units. Give excess to the same puddle for its normal spread pass.</summary>
    private void SpillExcess(TileRef tile, Solution excess)
    {
        if (_turf.GetContentTileDefinition(tile).WGLiquidDepth > 0)
        {
            _puddles.TrySpillAt(tile, excess, out _, sound: false);
            return;
        }

        var room = FixedPoint2.New(1000);
        if (_puddles.TryGetPuddle(tile, out var existing))
            room = FixedPoint2.Max(0, room - _puddles.CurrentVolume(existing));
        var first = excess.SplitSolution(FixedPoint2.Min(room, excess.Volume));
        if (first.Volume > 0)
            _puddles.TrySpillAt(tile, first, out existing, sound: false);

        if (excess.Volume > 0 && _solutions.TryGetSolution(existing, "puddle", out var target, out var mix))
        {
            // The solution overflow relay otherwise removes the surplus before the spreader can run.
            mix.MaxVolume = FixedPoint2.Max(mix.MaxVolume, mix.Volume + excess.Volume);
            _solutions.ForceAddSolution(target.Value, excess);
        }
    }

    private void OnSeal(ref AirtightChanged ev)
    {
        var (grid, at) = ev.Position;
        if (!TryComp<WGBasinGridComponent>(grid, out var state) || state.Cells.Count == 0)
            return;
        if (state.Beds.Contains(at))
        {
            Invalidate(grid, state, at);
            return;
        }
        // Opening a wall beside a full bed only needs a new overflow check.
        foreach (var dir in Neighbours)
        {
            if (state.Cells.TryGetValue(at + dir, out var pool) && pool.Mix.Volume > pool.Capacity)
                _levels.Add((grid, pool));
        }
    }

    private void OnTiles(Entity<WGBasinGridComponent> ent, ref TileChangedEvent args)
    {
        if (ent.Comp.Cells.Count == 0)
            return;
        foreach (var change in args.Changes)
        {
            if (_turf.GetContentTileDefinition(change.OldTile).WGBasinDepth !=
                _turf.GetContentTileDefinition(change.NewTile).WGBasinDepth)
                Invalidate(ent, ent.Comp, change.GridIndices);
        }
    }

    /// <summary>A new link may join several pools. A removed link can split only its own pool.</summary>
    private void Invalidate(EntityUid grid, WGBasinGridComponent state, Vector2i at)
    {
        if (state.Cells.TryGetValue(at, out var source))
            state.DirtyBasins.Add(source);
        foreach (var dir in Neighbours)
        {
            if (state.Cells.TryGetValue(at + dir, out var neighbour))
                state.DirtyBasins.Add(neighbour);
        }
        if (state.DirtyBasins.Count > 0)
            _rebuild.Add(grid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        while (_fills.TryDequeue(out var marker))
        {
            if (TerminatingOrDeleted(marker))
                continue;
            var xf = Transform(marker);
            if (marker.Comp.Fraction > 0 && _proto.HasIndex(marker.Comp.Reagent) &&
                xf.GridUid is { } grid && TryComp<MapGridComponent>(grid, out var map) &&
                _map.TryGetTileRef(grid, map, xf.Coordinates, out var tile))
                Fill(tile, new Solution(), marker.Comp);
            QueueDel(marker);
        }

        UpdateEnvironment();
        _updates.AddRange(_levels);
        _levels.Clear();
        foreach (var (owner, basin) in _updates)
        {
            if (!TerminatingOrDeleted(owner) && TryComp<WGBasinGridComponent>(owner, out var current) &&
                !current.DirtyBasins.Contains(basin) && TryComp<MapGridComponent>(owner, out var map))
                Settle((owner, map), current, basin);
        }
        _updates.Clear();
        if (_rebuild.Count == 0)
            return;
        foreach (var uid in _rebuild.ToArray())
        {
            _rebuild.Remove(uid);
            if (!TerminatingOrDeleted(uid) && TryComp<WGBasinGridComponent>(uid, out var state) &&
                TryComp<MapGridComponent>(uid, out var grid))
                Rebuild((uid, grid), state);
        }
    }

    /// <summary>Repartition the old columns by wet depth. Removed floor displaces its share into the remaining bed.</summary>
    private void Rebuild(Entity<MapGridComponent> grid, WGBasinGridComponent state)
    {
        var old = state.DirtyBasins.ToArray();
        state.DirtyBasins.Clear();
        foreach (var source in old)
        foreach (var cell in source.Beds.Keys)
            state.Cells.Remove(cell);
        var next = new HashSet<WGBasin>();
        var shares = new Dictionary<WGBasin, double>();
        foreach (var source in old)
        {
            _levels.Remove((grid.Owner, source));
            shares.Clear();
            var levelMm = 1000d * source.Level.Surface(source.Mix.Volume);
            double total = 0;
            foreach (var (cell, depth) in source.Beds)
            {
                if (Bed(grid, cell) <= 0)
                {
                    // OnSplit has already removed transferred cells. Only a missing bed opens the bottom.
                    if (!_map.TryGetTile(grid.Comp, cell, out var tile) || tile.IsEmpty || _turf.IsSpace(tile))
                        state.Breaches.Add(cell);
                    _flood.SetBedColumn(grid, cell, default);
                    continue;
                }
                total += AddShare(grid, state, cell, depth + levelMm, shares);
            }

            var left = shares.Count;
            foreach (var (target, share) in shares)
            {
                next.Add(target);
                var volume = source.Mix.Volume;
                var take = --left == 0 ? volume : FixedPoint2.FromCents((int) Math.Round(volume.Value *
                    (total > 0 ? share / total : 1d / (left + 1))));
                target.Frozen |= source.Frozen;
                target.Mix.AddSolution(source.Mix.SplitSolution(take), _proto);
                total -= share;
            }

            if (source.Mix.Volume > 0)
            {
                foreach (var cell in source.Beds.Keys)
                {
                    if (!_map.TryGetTileRef(grid, grid.Comp, cell, out var tile) || tile.Tile.IsEmpty)
                        continue;
                    SpillExcess(tile, source.Mix);
                    break;
                }
            }
            QueueDel(source.Holder);
        }
        SettleTransfers(grid, state, next);
    }

    /// <summary>Group surviving columns by destination before rounding any transferred volume.</summary>
    private double AddShare(Entity<MapGridComponent> grid, WGBasinGridComponent state, Vector2i cell,
        double depthMm, Dictionary<WGBasin, double> shares)
    {
        if (!state.Cells.TryGetValue(cell, out var target))
            target = Discover(grid, state, cell);
        var share = Math.Max(0, depthMm);
        shares[target] = shares.GetValueOrDefault(target) + share;
        return share;
    }

    /// <summary>React each destination once after all contributing basins have transferred.</summary>
    private void SettleTransfers(Entity<MapGridComponent> grid, WGBasinGridComponent state, HashSet<WGBasin> changed)
    {
        foreach (var basin in changed)
        {
            _solutions.UpdateChemicals(basin.Holder);
            Settle(grid, state, basin);
        }
    }
}
