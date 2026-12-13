using System.Linq;
using System.Runtime.InteropServices;
using Content.Server.Atmos.Components;
using Content.Server.Destructible;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Shared._WG.Shuttles;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Tag;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Shuttles.Systems;

/// <summary>
/// Feeds hull telemetry to shuttle consoles that ask for it: structure condition, fuel, and, when the
/// whole-ship view is on screen, fires, pressure and dead power. Only listening consoles get a sweep,
/// whose structure survey reads the flown grids' own anchored structures, and only tiles with something
/// to report are sent. A grid's first pilot also triggers one hull-only survey.
/// </summary>
public sealed partial class ShipStatusSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private TagSystem _tags = default!;

    /// <summary>
    /// How often a listening console is refreshed. Fast enough to watch a fire spread, slow enough
    /// that the sweep doesn't matter.
    /// </summary>
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    /// <summary>Turns each interval is split into. A hull is swept on one of them, so they don't all land on one tick.</summary>
    private const int SweepTurns = 5;

    private static readonly TimeSpan TurnInterval = UpdateInterval / SweepTurns;

    private int _turn;

    /// <summary>
    /// Ceiling on reported tiles per ship, so a catastrophically wrecked capital can't flood the wire.
    /// </summary>
    private const int MaxReportedTiles = 4000;

    /// <summary>
    /// Structures above this condition aren't worth drawing.
    /// </summary>
    private const float DamageReportThreshold = 0.98f;

    private const float MinNominalPressure = 80f;
    private const float MaxNominalPressure = 130f;

    /// <summary>
    /// Below this a tile counts as vented for the summary readout.
    /// </summary>
    private const float VentedPressure = 20f;

    /// <summary>
    /// Consoles currently showing the view, and which overlays each is drawing.
    /// </summary>
    private readonly Dictionary<EntityUid, Dictionary<EntityUid, (ShipOverlays Overlays, bool HullOnly)>> _listeners = new();

    /// <summary>
    /// Refilled each sweep: the tiles being reported, keyed by grid then tile. A swept grid keeps its
    /// dictionary between sweeps so it isn't regrown from empty every second.
    /// </summary>
    private readonly Dictionary<EntityUid, Dictionary<Vector2i, ShipTileStatus>> _gridTiles = new();

    /// <summary>Scratch list for dropping the buffers of grids no longer swept.</summary>
    private readonly List<EntityUid> _staleSweepGrids = new();

    /// <summary>Starts part way through the second, off the tick other one-second systems run on.</summary>
    private TimeSpan _nextUpdate = TimeSpan.FromSeconds(0.4);

    /// <summary>The last sweep each console was sent and when, so a hull that reads the same isn't sent again.</summary>
    private readonly Dictionary<EntityUid, (ShipStatusMessage Message, TimeSpan Sent)> _lastSent = new();

    /// <summary>How long an unchanged sweep is held back before it is sent anyway.</summary>
    private static readonly TimeSpan ResendInterval = TimeSpan.FromSeconds(5);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GridSplitEvent>(OnHullSplit);
        InitializeHullConstruction();

        Subs.BuiEvents<ShuttleConsoleComponent>(ShuttleConsoleUiKey.Key, subs =>
        {
            subs.Event<ShipStatusRequestMessage>(OnStatusRequest);
        });
    }

    private void OnStatusRequest(Entity<ShuttleConsoleComponent> ent, ref ShipStatusRequestMessage args)
    {
        if (!args.Active)
        {
            if (_listeners.TryGetValue(ent, out var listeners))
            {
                listeners.Remove(args.Actor);
                if (listeners.Count == 0)
                    _listeners.Remove(ent);
            }
            return;
        }

        _listeners.GetOrNew(ent)[args.Actor] = (args.Overlays, args.HullOnly);

        // The client only sends this on a change, so answering every time keeps switching to the tab
        // or flipping an overlay from leaving a second of blank screen.
        SweepAndSend(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextUpdate)
            return;

        _nextUpdate += TurnInterval;
        if (_nextUpdate <= _timing.CurTime)
            _nextUpdate = _timing.CurTime + TurnInterval;

        var turn = _turn;
        _turn = (turn + 1) % SweepTurns;
        if (turn == 0)
        {
            ForgetDeletedHulls();
            DropStaleListeners();
        }

        if (_listeners.Count == 0)
        {
            ReleaseSweepBuffers(null);
            return;
        }

        // One sweep covers every console listening to a hull, so having several open costs no more than one.
        var grids = new Dictionary<EntityUid, List<EntityUid>>();

        foreach (var console in _listeners.Keys)
        {
            if (TerminatingOrDeleted(console) || GetConsoleGrid(console) is not { } grid)
                continue;

            grids.GetOrNew(grid).Add(console);
        }

        if (turn == 0)
        {
            ReleaseSweepBuffers(grids);
            GatherFuel(grids.Keys.ToHashSet());
        }

        foreach (var grid in grids.Keys)
        {
            if ((uint) grid.Id % SweepTurns != turn)
                grids.Remove(grid);
        }

        if (grids.Count == 0)
            return;

        var detailed = grids.Where(pair => pair.Value.Any(console => _listeners[console].Values.Any(request => !request.HullOnly)))
            .Select(pair => pair.Key).ToHashSet();
        GatherTiles(grids.Keys.ToHashSet(), detailed, fuel: false);

        foreach (var (grid, consoles) in grids)
        {
            foreach (var console in consoles)
            {
                var request = GetRequest(console);
                var message = BuildMessage(grid, request.Overlays, request.HullOnly);
                if (_lastSent.TryGetValue(console, out var last)
                    && _timing.CurTime - last.Sent < ResendInterval
                    && SameStatus(last.Message, message))
                    continue;

                _lastSent[console] = (message, _timing.CurTime);
                _ui.ServerSendUiMessage(console, ShuttleConsoleUiKey.Key, message);
            }
        }
    }

    /// <summary>Drops the consoles and viewers that have closed the window since they asked.</summary>
    private void DropStaleListeners()
    {
        // ShuttleConsoleSystem already owns the BoundUIClosedEvent subscription for these consoles, and
        // Robust only allows one per component, so drop stale listeners by checking the UI instead.
        foreach (var console in _listeners.Keys.ToArray())
        {
            if (!Exists(console) || !_ui.IsUiOpen(console, ShuttleConsoleUiKey.Key))
            {
                _listeners.Remove(console);
                continue;
            }
            var actors = _ui.GetActors(console, ShuttleConsoleUiKey.Key).ToHashSet();
            var listeners = _listeners[console];
            foreach (var actor in listeners.Keys.Where(actor => !actors.Contains(actor)).ToArray())
                listeners.Remove(actor);
            if (listeners.Count == 0)
                _listeners.Remove(console);
        }

        foreach (var console in _lastSent.Keys.Where(console => !_listeners.ContainsKey(console)).ToArray())
            _lastSent.Remove(console);
    }

    /// <summary>
    /// Sweeps the hull this console flies and returns what it found. Null if the console isn't on a grid.
    /// </summary>
    public ShipStatusMessage? GetStatus(EntityUid console, ShipOverlays overlays = ShipOverlays.All, bool hullOnly = false)
    {
        if (GetConsoleGrid(console) is not { } grid)
            return null;

        var grids = new HashSet<EntityUid> { grid };
        GatherTiles(grids, hullOnly ? new HashSet<EntityUid>() : grids);
        return BuildMessage(grid, overlays, hullOnly);
    }

    /// <summary>Shared helm messages retain every viewer's requested overlays and detail level.</summary>
    private (ShipOverlays Overlays, bool HullOnly) GetRequest(EntityUid console)
    {
        var overlays = ShipOverlays.None;
        var hullOnly = true;
        foreach (var request in _listeners[console].Values)
        {
            overlays |= request.Overlays;
            hullOnly &= request.HullOnly;
        }
        return (overlays, hullOnly);
    }

    private void SweepAndSend(EntityUid console)
    {
        var request = GetRequest(console);
        if (GetStatus(console, request.Overlays, request.HullOnly) is not { } message)
            return;

        _lastSent[console] = (message, _timing.CurTime);
        _ui.ServerSendUiMessage(console, ShuttleConsoleUiKey.Key, message);
    }

    /// <summary>Whether two sweeps would draw the same: same hull, same tiles in the same order, same summary.</summary>
    private static bool SameStatus(ShipStatusMessage a, ShipStatusMessage b)
    {
        if (a.Grid != b.Grid || a.Tiles.Count != b.Tiles.Count || !a.Summary.Equals(b.Summary))
            return false;

        for (var i = 0; i < a.Tiles.Count; i++)
        {
            var x = a.Tiles[i];
            var y = b.Tiles[i];
            if (x.Index != y.Index || x.Integrity != y.Integrity || x.Pressure != y.Pressure || x.Flags != y.Flags)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Resolves what the console is actually flying, which is not its own grid for drone consoles.
    /// </summary>
    private EntityUid? GetConsoleGrid(EntityUid console)
    {
        var ev = new ConsoleShuttleEvent { Console = console };
        RaiseLocalEvent(console, ref ev);

        if (ev.Console is not { } target || !TryComp(target, out TransformComponent? xform))
            return null;

        return xform.GridUid;
    }

    /// <summary>Drops the per-grid sweep buffers of grids the periodic sweep no longer covers.</summary>
    private void ReleaseSweepBuffers(Dictionary<EntityUid, List<EntityUid>>? swept)
    {
        foreach (var grid in _gridTiles.Keys)
        {
            if (swept == null || !swept.ContainsKey(grid))
                _staleSweepGrids.Add(grid);
        }

        foreach (var grid in _staleSweepGrids)
        {
            _gridTiles.Remove(grid);
            _hullStructures.Remove(grid);
        }
        _staleSweepGrids.Clear();

        foreach (var grid in _fuelReserves.Keys)
        {
            if (swept == null || !swept.ContainsKey(grid))
                _fuelReserves.Remove(grid);
        }
    }

    private void GatherTiles(HashSet<EntityUid> grids, HashSet<EntityUid> detailed, bool fuel = true)
    {
        _hullIntegrity.Clear();

        // Clearing keeps each grid's capacity; only grids in this sweep are read afterwards.
        foreach (var grid in grids)
        {
            if (_gridTiles.TryGetValue(grid, out var tiles))
                tiles.Clear();
            else
                _gridTiles[grid] = new Dictionary<Vector2i, ShipTileStatus>();

            if (_hullStructures.TryGetValue(grid, out var structures))
                structures.Clear();
            else
                _hullStructures[grid] = new Dictionary<Vector2i, (float Capacity, float Remaining)>();
        }

        GatherDamage(grids, detailed);
        GatherHullIntegrity(grids);
        if (fuel)
            GatherFuel(grids);
        if (detailed.Count > 0)
        {
            GatherPower(detailed);
            GatherAtmos(detailed);
        }
    }

    /// <summary>Reads each listened grid's own anchored structures, which are direct children of the grid.</summary>
    private void GatherDamage(HashSet<EntityUid> grids, HashSet<EntityUid> detailed)
    {
        var destructibles = GetEntityQuery<DestructibleComponent>();
        var damageables = GetEntityQuery<DamageableComponent>();
        var xforms = GetEntityQuery<TransformComponent>();

        foreach (var grid in grids)
        {
            if (!TryComp(grid, out MapGridComponent? gridComp) || !xforms.TryGetComponent(grid, out var gridXform))
                continue;

            var showDamage = detailed.Contains(grid);
            var tiles = _gridTiles[grid];
            var structures = _hullStructures[grid];
            var children = gridXform.ChildEnumerator;

            while (children.MoveNext(out var uid))
            {
                if (!destructibles.TryGetComponent(uid, out var destructible)
                    || !damageables.TryGetComponent(uid, out var damageable)
                    || !xforms.TryGetComponent(uid, out var xform)
                    || !xform.Anchored)
                    continue;

                if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                    continue;

                var hull = IsHullStructure(uid);
                // Healthy furniture and machinery do not need destruction-threshold or tile lookups.
                if (!hull && (!showDamage || damageable.TotalDamage <= 0))
                    continue;

                // A surveyed structure keeps the threshold it was measured against.
                HullSurvey known = default;
                var surveyed = hull && _surveyedHull.TryGetValue(uid, out known) && known.Grid == grid;
                float capacity;
                if (surveyed)
                {
                    capacity = known.Capacity;
                }
                else
                {
                    var destroyedAt = _destructible.DestroyedAt(uid, destructible);

                    // Entities with no destruction threshold have no meaningful condition to report.
                    if (destroyedAt <= 0 || destroyedAt == FixedPoint2.MaxValue)
                        continue;

                    capacity = destroyedAt.Float();
                }

                var index = _maps.TileIndicesFor(grid, gridComp, xform.Coordinates);
                var remaining = Math.Clamp(capacity - damageable.TotalDamage.Float(), 0f, capacity);
                if (hull)
                {
                    if (!surveyed || known.Index != index)
                        ObserveHullStructure(uid, grid, index, capacity);
                    // One hash per structure instead of a read and a write.
                    ref var structure = ref CollectionsMarshal.GetValueRefOrAddDefault(structures, index, out _);
                    structure = (structure.Capacity + capacity, structure.Remaining + remaining);
                }
                var integrity = remaining / capacity;

                if (!showDamage || integrity > DamageReportThreshold)
                    continue;

                ref var status = ref CollectionsMarshal.GetValueRefOrAddDefault(tiles, index, out _);

                // The worst structure on a tile is the one worth showing.
                if ((status.Flags & ShipTileFlags.Damaged) == 0 || integrity < status.Integrity / 255f)
                    status.Integrity = (byte)(integrity * 255f);

                status.Index = index;
                status.Flags |= ShipTileFlags.Damaged;
            }
        }
    }

    private void GatherPower(HashSet<EntityUid> grids)
    {
        var receivers = GetEntityQuery<ApcPowerReceiverComponent>();
        var xforms = GetEntityQuery<TransformComponent>();

        foreach (var grid in grids)
        {
            if (!TryComp(grid, out MapGridComponent? gridComp) || !xforms.TryGetComponent(grid, out var gridXform))
                continue;

            var tiles = _gridTiles[grid];
            var children = gridXform.ChildEnumerator;

            while (children.MoveNext(out var uid))
            {
                if (!receivers.TryGetComponent(uid, out var receiver) || receiver.Powered
                    || !xforms.TryGetComponent(uid, out var xform) || !xform.Anchored)
                    continue;

                var index = _maps.TileIndicesFor(grid, gridComp, xform.Coordinates);
                var status = tiles.GetValueOrDefault(index);

                status.Index = index;
                status.Flags |= ShipTileFlags.Unpowered;
                tiles[index] = status;
            }
        }
    }

    private void GatherAtmos(HashSet<EntityUid> grids)
    {
        foreach (var grid in grids)
        {
            if (!TryComp(grid, out GridAtmosphereComponent? atmos))
                continue;

            var tiles = _gridTiles[grid];

            foreach (var (index, tile) in atmos.Tiles)
            {
                // Tiles outside the hull aren't damage, they're just space.
                if (tile.Space || tile.Air == null)
                    continue;

                var pressure = tile.Air.Pressure;
                var onFire = tile.Hotspot.Valid;
                var offNominal = pressure < MinNominalPressure || pressure > MaxNominalPressure;

                if (!onFire && !offNominal)
                    continue;

                var status = tiles.GetValueOrDefault(index);
                status.Index = index;

                if (onFire)
                    status.Flags |= ShipTileFlags.Fire;

                if (offNominal)
                {
                    status.Flags |= ShipTileFlags.Pressure;
                    status.Pressure = (byte)Math.Clamp(pressure / 2f, 0f, 255f);
                }

                tiles[index] = status;
            }
        }
    }

    /// <summary>
    /// Counts everything for the summary, but only sends tiles for overlays the console is drawing.
    /// </summary>
    private ShipStatusMessage BuildMessage(EntityUid grid, ShipOverlays overlays, bool hullOnly = false)
    {
        var summary = new ShipStatusSummary
        {
            WorstIntegrity = 1f,
            HullIntegrity = _hullIntegrity.GetValueOrDefault(grid, 1f),
            Fuel = _fuelReserves.GetValueOrDefault(grid),
        };
        var list = new List<ShipTileStatus>();
        var wanted = (ShipTileFlags)overlays;

        if (hullOnly || !_gridTiles.TryGetValue(grid, out var tiles))
            return new ShipStatusMessage(GetNetEntity(grid), list, summary);

        foreach (var status in tiles.Values)
        {
            if ((status.Flags & ShipTileFlags.Damaged) != 0)
            {
                summary.DamagedTiles++;
                summary.WorstIntegrity = Math.Min(summary.WorstIntegrity, status.Integrity / 255f);
            }

            if ((status.Flags & ShipTileFlags.Fire) != 0)
                summary.FireTiles++;

            if ((status.Flags & ShipTileFlags.Unpowered) != 0)
                summary.UnpoweredTiles++;

            if ((status.Flags & ShipTileFlags.Pressure) != 0 && status.Pressure * 2f < VentedPressure)
                summary.VentedTiles++;

            var drawn = status.Flags & wanted;

            if (drawn == ShipTileFlags.None)
                continue;

            if (list.Count >= MaxReportedTiles)
            {
                summary.Truncated = true;
                continue;
            }

            var trimmed = status;
            trimmed.Flags = drawn;
            list.Add(trimmed);
        }

        return new ShipStatusMessage(GetNetEntity(grid), list, summary);
    }
}
