using System.Linq;
using Content.Server._WG.EngineCompat;
using Content.Server._WG.Planets.Atmosphere;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Robust.Server.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Liquids;

/// <summary>Liquid trapped inside a hull, measured in reagent units.</summary>
[RegisterComponent]
public sealed partial class WGFloodComponent : Component
{
    internal string Reagent = "Water";
    internal Color Tint;
    internal readonly Dictionary<Vector2i, FixedPoint2> Water = new();
    internal readonly Dictionary<Vector2i, Vector2i> Supply = new();
    internal readonly List<Vector2i> Reroute = new();
    internal int Invalidated;
    internal bool Admitting;
    internal bool Seabed;
    internal readonly Queue<Vector2i> Frontier = new();
    internal readonly HashSet<Vector2i> Deck = new();
    internal readonly HashSet<Vector2i> Edges = new();
    internal readonly Dictionary<Vector2i, WGLiquidColumn> CoveredBeds = new();
    internal readonly HashSet<Vector2i> Queued = new();
    internal readonly HashSet<Vector2i> Changes = new();
    internal readonly Queue<Vector2i> Pending = new();
    internal readonly Dictionary<Vector2i, DrainSearch> Drains = new();
    internal bool Reindex = true;
    internal bool InitialIndex;
    internal Vector2i ScanStart;
    internal Vector2i ScanEnd;
    internal Vector2i Cursor;
    internal bool Rebuild;
    internal bool Afloat;
    internal float Flooded;
    internal int OverloadedSteps;
    internal int AlarmStage;
    internal TimeSpan NextAlarm;
    internal TimeSpan NextSpray;
}

/// <summary>A bounded breadth-first search continues from its last wet cell between pump strokes.</summary>
internal sealed class DrainSearch
{
    internal DrainQueue Pending;
    internal DrainQueue Refilled;
    internal bool Invalid;
    private DrainSearch? _parent;
    private int _size = 1;

    internal DrainSearch Root => _parent == null ? this : _parent = _parent.Root;

    /// <summary>Join two searches without relabelling visited tiles or copying their remaining work.</summary>
    internal DrainSearch Join(DrainSearch other)
    {
        if (_size < other._size)
            return other.Join(this);
        other._parent = this;
        _size += other._size;
        Pending.Append(ref other.Pending);
        Refilled.Append(ref other.Refilled);
        return this;
    }
}

/// <summary>Splice whole pump queues in constant time. Each search starts with a single reusable buffer.</summary>
internal struct DrainQueue
{
    private sealed class Batch
    {
        internal readonly Queue<Vector2i> Cells = new();
        internal Batch? Next;
    }

    private Batch? _head;
    private Batch? _tail;

    internal void Enqueue(Vector2i at)
    {
        _tail ??= _head = new Batch();
        _tail.Cells.Enqueue(at);
    }

    internal bool TryPeek(out Vector2i at)
    {
        at = default;
        return _head != null && _head.Cells.TryPeek(out at);
    }

    internal void Dequeue()
    {
        _head!.Cells.Dequeue();
        if (_head.Cells.Count == 0 && _head.Next != null)
            _head = _head.Next;
    }

    internal void Append(ref DrainQueue other)
    {
        if (other.TryPeek(out _))
        {
            if (TryPeek(out _))
                _tail!.Next = other._head;
            else
                _head = other._head;
            _tail = other._tail;
        }
        other = default;
    }
}

/// <summary>Doors and holes wake a hull. Only open routes to the sea admit water.</summary>
public sealed partial class WGFloodSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _air = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WGLiquidSystem _liquids = default!;
    [Dependency] private WGGridSplitOriginSystem _splits = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private WGSeaSpillSystem _spills = default!;

    private static readonly Color FloodTint = Color.FromHex("#337790");
    private static readonly Vector2i[] Sides = { Vector2i.Up, Vector2i.Right, Vector2i.Down, Vector2i.Left };
    private readonly HashSet<EntityUid> _active = new();
    private readonly List<EntityUid> _work = new();
    private const int FloodBudget = 64;
    private const int IndexBudget = 1024;
    private const int DrainBudget = 256;
    internal long ScannedCells;
    private int _first;
    private TimeSpan _next;

    /// <summary>Number of hulls with pending work.</summary>
    public int Active => _active.Count;

    public override void Initialize()
    {
        base.Initialize();
        InitializeHullContact();
        SubscribeLocalEvent<AirtightChanged>(OnSeal);
        SubscribeLocalEvent<WGFloodComponent, TileChangedEvent>(OnFloor);
        SubscribeLocalEvent<WGFloodComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<PostGridSplitEvent>(OnSplit);
    }

    private void OnShutdown(Entity<WGFloodComponent> ent, ref ComponentShutdown args)
    {
        _active.Remove(ent);
    }

    private void OnSeal(ref AirtightChanged ev)
    {
        if (!TryComp<WGFloodComponent>(ev.Position.Grid, out var state))
            return;

        InvalidateDrain(state, ev.Position.Tile);
        // A wall on bare rock can seal an adjoining floor even without a floor of its own.
        QueueChange(state, ev.Position.Tile, neighbours: state.Seabed);
        Wake(ev.Position.Grid);
    }

    private static void QueueChange(WGFloodComponent state, Vector2i at, bool neighbours)
    {
        state.Changes.Add(at);
        if (!neighbours)
            return;
        foreach (var side in Sides)
            state.Changes.Add(at + side);
    }

    /// <summary>Use the same floor boundary as terrain atmospherics, including on maps with atmos disabled.</summary>
    private bool BuiltFloor(Tile tile, WGTerrainAtmosphereComponent? terrain)
    {
        if (tile.IsEmpty || terrain != null && terrain.OpenTiles.Contains(tile.TypeId))
            return false;
        var def = _turf.GetContentTileDefinition(tile);
        return def.WGBedDepth <= 0f && def.ID != "WGIslandBase" && def.WGLiquidDepth <= 0f;
    }

    private void OnFloor(Entity<WGFloodComponent> ent, ref TileChangedEvent ev)
    {
        var terrain = ent.Comp.Seabed ? CompOrNull<WGTerrainAtmosphereComponent>(ent) : null;
        foreach (var change in ev.Changes)
        {
            if (ent.Comp.Seabed && BuiltFloor(change.OldTile, terrain) == BuiltFloor(change.NewTile, terrain))
                continue;
            if (ent.Comp.Seabed || change.OldTile.IsEmpty != change.NewTile.IsEmpty)
                InvalidateDrain(ent.Comp, change.GridIndices);
            QueueChange(ent.Comp, change.GridIndices, neighbours: true);
        }
        if (!ent.Comp.Seabed)
            _contacts.Add(ent.Owner);
        else if (ent.Comp.Changes.Count == 0)
            return;
        Wake(ent);
    }

    private void OnSplit(ref PostGridSplitEvent args)
    {
        if (!TryComp<WGFloodComponent>(args.OldGrid, out var old) ||
            !TryComp<MapGridComponent>(args.Grid, out var grid))
            return;
        var offset = _splits.SplitOffset(args.OldGrid, args.Grid);
        var next = EnsureComp<WGFloodComponent>(args.Grid);
        next.Reagent = old.Reagent;
        next.Tint = old.Tint;
        // Preserve the water transfer synchronously, but skip dry splits altogether.
        if (old.Water.Count > 0)
        {
            TryComp<MapGridComponent>(args.OldGrid, out var source);
            foreach (var tile in _map.GetAllTiles(args.Grid, grid))
            {
                var oldCell = tile.GridIndices + offset;
                if (!old.Water.Remove(oldCell, out var volume))
                    continue;
                old.CoveredBeds.Remove(oldCell);
                Set((args.Grid, grid), next, tile.GridIndices, volume);
                if (source != null)
                    _liquids.SetColumn((args.OldGrid, source), oldCell, default);
                if (old.Water.Count == 0)
                    break;
            }
        }
        // Each piece of a wreck rises on its own once it is dry.
        if (HasComp<WGSunkHullComponent>(args.OldGrid))
            EnsureComp<WGSunkHullComponent>(args.Grid);
        old.Drains.Clear();
        next.Drains.Clear();
        next.Reindex = old.Reindex = true;
        _contacts.Add(args.Grid);
        _contacts.Add(args.OldGrid);
        Wake(args.Grid);
        Wake(args.OldGrid);
    }

    /// <summary>Request a new connectivity pass after a dive, breach or repair.</summary>
    public void Wake(EntityUid grid)
    {
        if (TerminatingOrDeleted(grid))
            return;
        var state = EnsureComp<WGFloodComponent>(grid);
        state.Rebuild = true;
        _active.Add(grid);
    }

    /// <summary>Keep pool chemistry and its latest level under any floodwater covering the rim.</summary>
    internal void SetBedColumn(Entity<MapGridComponent> grid, Vector2i at, WGLiquidColumn column)
    {
        if (!TryComp<WGFloodComponent>(grid, out var state))
            _liquids.SetColumn(grid, at, column);
        else if (!state.Water.ContainsKey(at))
            _liquids.SetColumn(grid, at, column with { Compartment = state.Seabed && state.Deck.Contains(at) });
        else if (column.Depth > 0)
            state.CoveredBeds[at] = column;
        else
            state.CoveredBeds.Remove(at);
    }

    private void Set(Entity<MapGridComponent> grid, WGFloodComponent state, Vector2i at, FixedPoint2 volume)
    {
        var wasWet = state.Water.TryGetValue(at, out var previous);
        var onDeck = state.Deck.Contains(at);
        if (onDeck)
            state.Flooded += (volume - previous).Float() / 1000f;
        if (volume <= 0)
        {
            state.Water.Remove(at);
            state.CoveredBeds.Remove(at, out var bed);
            _liquids.SetColumn(grid, at, bed with { Compartment = state.Seabed && onDeck });
            return;
        }

        state.Water[at] = volume;
        if (!wasWet)
        {
            SearchAt(state, at)?.Refilled.Enqueue(at);
            if (TryComp<WGBasinGridComponent>(grid, out var pools) && pools.Cells.ContainsKey(at) &&
                TryComp<WGLiquidSurfaceComponent>(grid, out var surface) && surface.Columns.TryGetValue(at, out var bed))
                state.CoveredBeds[at] = bed;
        }
        var depth = volume.Float() / 1000f;
        _liquids.SetColumn(grid, at, new WGLiquidColumn(depth, depth, state.Tint, false, Compartment: state.Seabed));
    }

    private static DrainSearch? SearchAt(WGFloodComponent state, Vector2i at) =>
        state.Drains.TryGetValue(at, out var search) && search.Root is { Invalid: false } root ? root : null;

    /// <summary>Stop pumps using a closed route immediately, even before the next flood step.</summary>
    private static void InvalidateDrain(WGFloodComponent state, Vector2i at)
    {
        if (!state.Drains.Remove(at, out var entry))
            return;

        var root = entry.Root;
        root.Invalid = true;
        root.Pending = root.Refilled = default;
    }

    /// <summary>Resume an adjacent search once when a boundary opens, even if its pump is currently off.</summary>
    private static void ExtendDrain(WGFloodComponent state, Vector2i at)
    {
        if (state.Drains.Count == 0 || SearchAt(state, at) != null)
            return;
        foreach (var dir in Sides)
        {
            if (SearchAt(state, at + dir) is not { } search)
                continue;
            state.Drains[at] = search;
            search.Pending.Enqueue(at);
            break;
        }
    }

    private bool Open(Entity<MapGridComponent> grid, WGFloodComponent? state, Vector2i at)
    {
        return (state is not { Seabed: true } || state.Deck.Contains(at)) &&
               _map.TryGetTile(grid.Comp, at, out var tile) && !tile.IsEmpty &&
               !_air.IsTileAirBlocked(grid, at, mapGridComp: grid.Comp);
    }

    /// <summary>Report only confirmed supply routes. A partial flood search cannot prove a seal.</summary>
    internal string IntakeStatus(EntityUid uid, Vector2i at)
    {
        if (!TryComp<MapGridComponent>(uid, out var grid))
            return "wg-bilge-blocked";
        var state = CompOrNull<WGFloodComponent>(uid);
        if (state is { Seabed: true } && !state.Deck.Contains(at))
        {
            if (!_map.TryGetTile(grid, at, out var floor) || !BuiltFloor(floor, CompOrNull<WGTerrainAtmosphereComponent>(uid)))
                return "wg-bilge-seabed";
            if (state.Rebuild || state.Pending.Count > 0)
                return "wg-bilge-checking";
        }
        if (!Open((uid, grid), state, at))
            return "wg-bilge-blocked";
        if (state == null)
            return "wg-bilge-ready";
        if (state.Rebuild || state.InitialIndex || state.Reroute.Count > 0 || state.Pending.Count > 0)
            return "wg-bilge-checking";
        if (state.Admitting && state.Supply.ContainsKey(at))
            return "wg-bilge-ingress";
        return state.Admitting && state.Frontier.Count > 0 ? "wg-bilge-checking" : "wg-bilge-isolated";
    }

    /// <summary>Drain only the connected compartment. An unsealed hull takes water back in.</summary>
    public Solution? Pump(EntityUid uid, Vector2i start, FixedPoint2 amount)
    {
        var taken = Drain(uid, start, amount);
        return taken > 0 ? new Solution(Comp<WGFloodComponent>(uid).Reagent, taken) { Temperature = _spills.FloodWater(uid, start) } : null;
    }

    /// <summary>Bilge pumps discharge directly overboard without creating a chemical container.</summary>
    internal FixedPoint2 Drain(EntityUid uid, Vector2i start, FixedPoint2 amount)
    {
        if (amount <= 0 || !TryComp<WGFloodComponent>(uid, out var state) || state.Water.Count == 0 ||
            !TryComp<MapGridComponent>(uid, out var grid))
            return FixedPoint2.Zero;
        var search = SearchAt(state, start);
        if (search == null)
        {
            if (!Open((uid, grid), state, start))
                return FixedPoint2.Zero;
            state.Drains[start] = search = new DrainSearch();
            search.Pending.Enqueue(start);
        }

        var taken = FixedPoint2.Zero;
        var budget = DrainBudget;
        while (budget-- > 0 && taken < amount)
        {
            var explore = search.Pending.TryPeek(out var at);
            if (!explore && !search.Refilled.TryPeek(out at))
                break;
            if (state.Water.TryGetValue(at, out var water))
            {
                var portion = FixedPoint2.Min(water, amount - taken);
                Set((uid, grid), state, at, water - portion);
                taken += portion;
                if (state.Supply.ContainsKey(at) && state.Queued.Add(at))
                {
                    state.Frontier.Enqueue(at);
                    _active.Add(uid);
                }
                if (portion < water)
                    break;
            }

            if (!explore)
            {
                search.Refilled.Dequeue();
                continue;
            }

            search.Pending.Dequeue();
            foreach (var dir in Sides)
            {
                var next = at + dir;
                if (SearchAt(state, next) is { } other)
                {
                    if (other != search)
                        search = search.Join(other);
                    continue;
                }
                if (!Open((uid, grid), state, next))
                    continue;

                state.Drains[next] = search;
                search.Pending.Enqueue(next);
            }
        }

        if (state.Water.Count == 0)
            state.Drains.Clear();
        return taken;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if ((_active.Count == 0 && _contacts.Count == 0) || _time.CurTime < _next)
            return;
        _next = _time.CurTime + TimeSpan.FromSeconds(0.5);
        Step();
    }

    /// <summary>Start an incremental scan of the hull bounds. Repairs update only the affected cells and their neighbours.</summary>
    private void Rebuild(Entity<MapGridComponent> grid, WGFloodComponent state)
    {
        state.Rebuild = false;
        var admitting = state.Seabed || state.Afloat || IsBelow(grid.Owner);
        if (state.Reindex || admitting != state.Admitting)
        {
            state.Admitting = admitting;
            state.Frontier.Clear();
            state.Queued.Clear();
            state.Supply.Clear();
            state.Reroute.Clear();
            state.Invalidated = 0;
            if (admitting && !state.Reindex)
            {
                foreach (var edge in state.Edges)
                    Expose(state, edge, edge);
            }
        }
        if (state.Reindex && !state.Seabed)
        {
            state.InitialIndex = true;
            state.Deck.Clear();
            state.Edges.Clear();
            state.Pending.Clear();
            state.Flooded = 0f;
            // A coordinate cursor stays valid when the deck changes between ticks.
            state.Cursor = state.ScanStart = (grid.Comp.LocalAABB.BottomLeft / grid.Comp.TileSize).Floored();
            state.ScanEnd = (grid.Comp.LocalAABB.TopRight / grid.Comp.TileSize).Ceiled();
            state.Reindex = false;
        }
        foreach (var at in state.Changes)
            state.Pending.Enqueue(at);
        state.Changes.Clear();
    }

    private static void Expose(WGFloodComponent state, Vector2i at, Vector2i source)
    {
        if (state.Supply.TryAdd(at, source) && state.Queued.Add(at))
            state.Frontier.Enqueue(at);
    }

    /// <summary>Only revoke paths that depended on a blocked cell. Find alternate routes from their borders.</summary>
    private static int Reroute(WGFloodComponent state, int budget)
    {
        var used = 0;
        while (state.Invalidated < state.Reroute.Count && used < budget)
        {
            var at = state.Reroute[state.Invalidated++];
            used++;
            foreach (var dir in Sides)
            {
                var next = at + dir;
                if (state.Supply.TryGetValue(next, out var source) && source == at)
                {
                    state.Supply.Remove(next);
                    state.Reroute.Add(next);
                }
            }
        }

        while (state.Invalidated == state.Reroute.Count && state.Invalidated > 0 && used < budget)
        {
            var at = state.Reroute[--state.Invalidated];
            state.Reroute.RemoveAt(state.Invalidated);
            used++;
            if (!state.Deck.Contains(at))
                continue;
            if (state.Edges.Contains(at))
                Expose(state, at, at);
            else
            {
                foreach (var dir in Sides)
                {
                    if (!state.Supply.ContainsKey(at + dir))
                        continue;
                    Expose(state, at, at + dir);
                    break;
                }
            }
        }
        return used;
    }

    private void IndexCell(Entity<MapGridComponent> grid, WGFloodComponent state, Vector2i at)
    {
        var filled = state.Water.GetValueOrDefault(at).Float() / 1000f;
        var terrain = state.Seabed ? CompOrNull<WGTerrainAtmosphereComponent>(grid) : null;
        var exists = _map.TryGetTile(grid.Comp, at, out var tile) && !tile.IsEmpty &&
                     (!state.Seabed || BuiltFloor(tile, terrain));
        var open = exists && !_air.IsTileAirBlocked(grid, at, mapGridComp: grid.Comp);
        var wasEdge = state.Edges.Remove(at);
        if (!open)
        {
            if (!exists)
                state.CoveredBeds.Remove(at);
            if (filled > 0)
                Set(grid, state, at, 0);
            state.Deck.Remove(at);
            if (state.Seabed && (exists || _liquids.HasColumn(grid, at)))
            {
                var column = _liquids.At(grid, at, tile);
                if (column.Compartment != exists)
                    _liquids.SetColumn(grid, at, column with { Compartment = exists });
            }
        }
        else
        {
            if (state.Deck.Add(at))
            {
                state.Flooded += filled;
                // New floors start submerged. Reopening a door between dry rooms adds no water.
                if (state.Seabed && !_liquids.At(grid, at, tile).Compartment)
                {
                    if (state.Water.Count == 0)
                        SampleSource(grid, state, at);
                    Set(grid, state, at, 1000);
                }
            }
            ExtendDrain(state, at);
            foreach (var dir in Sides)
            {
                var next = at + dir;
                if (_map.TryGetTile(grid.Comp, next, out var adjacent) && !adjacent.IsEmpty &&
                    (!state.Seabed || BuiltFloor(adjacent, terrain) || _air.IsTileAirBlocked(grid, next, mapGridComp: grid.Comp)))
                    continue;
                state.Edges.Add(at);
                break;
            }
        }

        if (!state.Admitting)
            return;
        if (state.Edges.Contains(at))
        {
            Expose(state, at, at);
            state.Supply[at] = at;
        }
        else if ((!open || wasEdge) && state.Supply.Remove(at))
            state.Reroute.Add(at);
        else if (open && !state.Supply.ContainsKey(at) && !state.InitialIndex)
            state.Reroute.Add(at);
    }

    /// <summary>Advance the flood front with a global cell budget. A full or sealed hull sleeps.</summary>
    public void Step()
    {
        CheckContacts();
        _work.Clear();
        _work.AddRange(_active);
        var budget = FloodBudget;
        var indexing = IndexBudget;
        for (var i = 0; i < _work.Count; i++)
        {
            var uid = _work[(_first + i) % _work.Count];
            if (!TryComp<WGFloodComponent>(uid, out var state) || !TryComp<MapGridComponent>(uid, out var grid) ||
                TerminatingOrDeleted(uid))
            {
                _active.Remove(uid);
                continue;
            }
            var rebuild = state.Rebuild;
            if (rebuild)
                Rebuild((uid, grid), state);

            var remaining = _work.Count - i;
            var allowance = (indexing + remaining - 1) / remaining;
            if (state.InitialIndex)
            {
                while (allowance > 0 && state.Cursor.Y < state.ScanEnd.Y)
                {
                    var at = state.Cursor;
                    state.Cursor = at.X + 1 < state.ScanEnd.X
                        ? at + Vector2i.Right
                        : new Vector2i(state.ScanStart.X, at.Y + 1);
                    allowance--;
                    indexing--;
                    ScannedCells++;
                    IndexCell((uid, grid), state, at);
                }
                if (state.Cursor.Y < state.ScanEnd.Y)
                {
                    RestartDryCount(uid);
                    continue;
                }
                state.InitialIndex = false;
            }
            var indexCells = Math.Min(state.Pending.Count, allowance);
            indexing -= indexCells;
            for (var j = 0; j < indexCells; j++)
                IndexCell((uid, grid), state, state.Pending.Dequeue());
            if (state.Pending.Count != 0)
            {
                RestartDryCount(uid);
                continue;
            }
            indexing -= Reroute(state, allowance - indexCells);
            if (state.Reroute.Count != 0)
            {
                RestartDryCount(uid);
                continue;
            }

            var cells = Math.Min(state.Frontier.Count, (budget + remaining - 1) / remaining);
            budget -= cells;
            for (var j = 0; j < cells; j++)
            {
                var at = state.Frontier.Dequeue();
                if (!state.Supply.ContainsKey(at))
                {
                    state.Queued.Remove(at);
                    continue;
                }
                if (state.Deck.Contains(at))
                {
                    var current = state.Water.GetValueOrDefault(at);
                    var volume = FixedPoint2.Min(1000, current + 250);
                    if (state.Water.Count == 0)
                        SampleSource((uid, grid), state, at);
                    if (volume != current)
                    {
                        Set((uid, grid), state, at, volume);
                        if (state.Afloat && state.Edges.Contains(at) && _time.CurTime >= state.NextSpray)
                            SprayBreach((uid, grid), state, at);
                    }
                    if (volume < 1000)
                        state.Frontier.Enqueue(at);
                    else
                        state.Queued.Remove(at);
                }
                else
                    state.Queued.Remove(at);

                foreach (var dir in Sides)
                {
                    var next = at + dir;
                    if (state.Deck.Contains(next))
                        Expose(state, next, at);
                }
            }
            if ((state.Seabed || !CheckBuoyancy((uid, grid), state)) && !CheckRefloat((uid, grid), state) &&
                state.Frontier.Count == 0)
                _active.Remove(uid);
        }
        if (_work.Count > 0)
            _first = (_first + 1) % _work.Count;
    }
}
