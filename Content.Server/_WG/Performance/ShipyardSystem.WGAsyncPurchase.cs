using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Server._WG.Performance;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Prometheus;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>Server cvars for buying a ship in two steps.</summary>
[CVarDefs]
public sealed class WGShipyardCVars
{
    /// <summary>
    /// Whether a ship bought at a shipyard console, or from a trader's used lot, is loaded over several ticks before the
    /// purchase goes through. Loading a big hull in the purchase itself held the tick for most of a second.
    /// </summary>
    public static readonly CVarDef<bool> AsyncPurchase =
        CVarDef.Create("wg.shipyard.async_purchase", true, CVar.SERVERONLY);
}

public sealed partial class ShipyardSystem
{
    [Dependency] private WGGridLoadSystem _wgGridLoad = default!;

    private static readonly Histogram WGPurchaseSeconds = Metrics.CreateHistogram(
        "wg_shipyard_purchase_seconds",
        "Longest tick of a shipyard console purchase, by step: loading the hull, then the purchase itself",
        new HistogramConfiguration
        {
            LabelNames = ["step"],
            Buckets = Histogram.ExponentialBuckets(0.005, 2, 10),
        });

    /// <summary>
    /// A purchase waiting for its hull: first for the load, then for the tick after the hull is put on the shipyard map,
    /// when it runs again as it came in.
    /// </summary>
    private sealed class WGPendingPurchase
    {
        public required ShipyardConsoleComponent Component;
        public required ShipyardConsolePurchaseMessage Message;
        public required ResPath Path;
        public required WGGridLoad Loading;
        public required long Ordered;

        /// <summary>The hull on the shipyard map, once loaded; the purchase takes it on the next tick.</summary>
        public EntityUid? Hull;

        public double WaitMs;
        public double PlaceMs;
    }

    private readonly Dictionary<EntityUid, WGPendingPurchase> _wgPendingPurchases = new();
    private readonly List<EntityUid> _wgReadyConsoles = new();

    /// <summary>The loaded hull a purchase running again takes in place of loading one.</summary>
    private (ResPath Path, EntityUid Grid)? _wgPreparedHull;

    /// <summary>Whether a purchase is waiting for its hull at this console.</summary>
    public bool WGIsPreparing(EntityUid console) => _wgPendingPurchases.ContainsKey(console);

    /// <summary>The hull loaded for the purchase waiting at this console, if it is loaded yet.</summary>
    internal EntityUid? WGPreparedHull(EntityUid console)
        => _wgPendingPurchases.TryGetValue(console, out var pending) ? pending.Hull : null;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        WGFinishPurchases();
    }

    /// <summary>
    /// Whether a purchase waits for its hull to be loaded. If so it has returned; the load is started, and the purchase
    /// runs again from the top once the hull is there, so every check (card, access, funds, voucher) is made on the state
    /// then.
    /// </summary>
    private bool WGDeferPurchase(EntityUid console, ShipyardConsoleComponent component,
        ShipyardConsolePurchaseMessage args, EntityUid player, VesselPrototype vessel)
    {
        if (!_configManager.GetCVar(WGShipyardCVars.AsyncPurchase)
            || _wgPreparedHull is { } prepared && prepared.Path == vessel.ShuttlePath)
            return false;

        if (_wgPendingPurchases.ContainsKey(console))
        {
            ConsolePopup(player, Loc.GetString("wg-shipyard-preparing-busy"));
            PlayDenySound(player, console, component);
            return true;
        }

        _wgPendingPurchases[console] = new WGPendingPurchase
        {
            Component = component,
            Message = args,
            Path = vessel.ShuttlePath,
            Loading = _wgGridLoad.Begin(vessel.ShuttlePath, urgent: true),
            Ordered = Stopwatch.GetTimestamp(),
        };
        ConsolePopup(player, Loc.GetString("wg-shipyard-preparing", ("vessel", vessel.Name)));
        return true;
    }

    /// <summary>
    /// Runs again each purchase whose hull was put on the shipyard map last tick, or else puts one loaded hull there, so
    /// moving a hull and the rest of a purchase never share a tick.
    /// </summary>
    private void WGFinishPurchases()
    {
        if (_wgPendingPurchases.Count == 0)
            return;

        _wgReadyConsoles.Clear();
        EntityUid? toPlace = null;
        foreach (var (console, pending) in _wgPendingPurchases)
        {
            if (pending.Hull != null)
                _wgReadyConsoles.Add(console);
            else if (toPlace == null && pending.Loading.Finished)
                toPlace = console;
        }

        foreach (var console in _wgReadyConsoles)
        {
            WGCompletePurchase(console);
        }

        if (_wgReadyConsoles.Count == 0 && toPlace is { } next)
            WGPrepareHull(next);
    }

    /// <summary>Puts the loaded hull on the shipyard map for the purchase at this console.</summary>
    private void WGPrepareHull(EntityUid console)
    {
        var pending = _wgPendingPurchases[console];
        if (TerminatingOrDeleted(console)
            || pending.Message.Actor is not { Valid: true } player
            || TerminatingOrDeleted(player))
        {
            _wgPendingPurchases.Remove(console);
            _wgGridLoad.Abort(pending.Loading);
            return;
        }

        SetupShipyardIfNeeded();
        var start = Stopwatch.GetTimestamp();
        // Beside the hulls already there, off by where the file has the grid.
        if (ShipyardMap is not { } map
            || pending.Loading.Grid is not { } hull
            || !TryComp<MapGridComponent>(hull, out var grid)
            || !_wgGridLoad.Place(pending.Loading, new EntityCoordinates(_map.GetMap(map),
                Transform(hull).LocalPosition + new Vector2(500f + _shuttleIndex, 1f))))
        {
            Log.Error($"Could not load {pending.Path} for a purchase at {ToPrettyString(console)}");
            _wgGridLoad.Abort(pending.Loading);
            WGFailPurchase(console, pending, player);
            return;
        }

        // The purchase moves the slot on again when it takes the hull. That leaves a gap; a hull loaded meanwhile by
        // anything else would otherwise land on top of this one.
        _shuttleIndex += grid.LocalAABB.Width + ShuttleSpawnBuffer;

        pending.Hull = hull;
        pending.PlaceMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        pending.WaitMs = Stopwatch.GetElapsedTime(pending.Ordered, start).TotalMilliseconds;
        WGPurchaseSeconds.WithLabels("load").Observe(Math.Max(pending.Loading.WorstMs, pending.PlaceMs) / 1000);
    }

    /// <summary>Runs the purchase at this console again, with its loaded hull at hand.</summary>
    private void WGCompletePurchase(EntityUid console)
    {
        var pending = _wgPendingPurchases[console];
        _wgPendingPurchases.Remove(console);
        var hull = pending.Hull!.Value;

        if (TerminatingOrDeleted(console)
            || pending.Message.Actor is not { Valid: true } player
            || TerminatingOrDeleted(player))
        {
            if (!TerminatingOrDeleted(hull))
                QueueDel(hull);
            return;
        }

        if (TerminatingOrDeleted(hull))
        {
            ConsolePopup(player, Loc.GetString("wg-shipyard-preparing-failed"));
            PlayDenySound(player, console, pending.Component);
            return;
        }

        var gc = GC.GetTotalPauseDuration();
        var start = Stopwatch.GetTimestamp();
        _wgPreparedHull = (pending.Path, hull);
        try
        {
            OnPurchaseMessage(console, pending.Component, pending.Message);
        }
        finally
        {
            // A purchase turned away before it took the hull leaves it on the shipyard map.
            if (_wgPreparedHull is { } unused && !TerminatingOrDeleted(unused.Grid))
                QueueDel(unused.Grid);
            _wgPreparedHull = null;
        }

        var purchaseMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var purchaseGcMs = (GC.GetTotalPauseDuration() - gc).TotalMilliseconds;
        WGPurchaseSeconds.WithLabels("purchase").Observe(purchaseMs / 1000);

        if (!TerminatingOrDeleted(hull) && HasComp<ShuttleDeedComponent>(hull))
        {
            var load = pending.Loading;
            Log.Info($"Bought {pending.Path} at {ToPrettyString(console)}: ready after {pending.WaitMs:0} ms, load {load.SpentMs:0} ms "
                     + $"over {load.Ticks} ticks, worst {load.WorstMs:0} ({load.Entities} entities), move {pending.PlaceMs:0} ms, "
                     + $"purchase {purchaseMs:0} ms (GC {purchaseGcMs:0} ms).");
        }
    }

    /// <summary>Tells the buyer the ship couldn't be prepared and drops the order.</summary>
    private void WGFailPurchase(EntityUid console, WGPendingPurchase pending, EntityUid player)
    {
        _wgPendingPurchases.Remove(console);
        ConsolePopup(player, Loc.GetString("wg-shipyard-preparing-failed"));
        PlayDenySound(player, console, pending.Component);
    }

    /// <summary>
    /// Puts a hull on the shipyard map: the one loaded for a purchase running again, otherwise loaded from its file.
    /// </summary>
    private bool WGLoadHull(ResPath path, Vector2 offset, [NotNullWhen(true)] out Entity<MapGridComponent>? grid)
    {
        if (_wgPreparedHull is { } prepared && prepared.Path == path
            && TryComp<MapGridComponent>(prepared.Grid, out var gridComp))
        {
            // Used once: a second load in the same purchase reads the file as before.
            _wgPreparedHull = null;
            grid = (prepared.Grid, gridComp);
            return true;
        }

        return _mapLoader.TryLoadGrid(ShipyardMap!.Value, path, out grid, offset: offset);
    }
}
