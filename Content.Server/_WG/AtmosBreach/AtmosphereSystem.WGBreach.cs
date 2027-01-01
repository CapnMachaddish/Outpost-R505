using Content.Server.Atmos.Components;
using Content.Server.Atmos.Piping.Components;
using Content.Server.Atmos.Piping.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Chat.Managers;
using Content.Server._WG.AtmosBreach;
using Content.Shared._WG.AtmosBreach;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Database;
using Robust.Shared.Prototypes;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    [Dependency] private AtmosDeviceSystem _wgDevices = default!;
    [Dependency] private IChatManager _wgChat = default!;

    private static readonly EntProtoId WGBreachMarker = "WGAtmosBreachMarker";

    /// <summary>A gap this long between two depressurizations of one room ends its run.</summary>
    private static readonly TimeSpan WGBreachGap = TimeSpan.FromSeconds(5);

    /// <summary>How long a looping room leaks through ordinary gas sharing instead of space wind.</summary>
    private static readonly TimeSpan WGBreachQuietTime = TimeSpan.FromMinutes(10);

    /// <summary>How long a looping room is remembered after it stops, so one that starts again doesn't alert again.</summary>
    private static readonly TimeSpan WGBreachMemory = TimeSpan.FromHours(1);

    /// <summary>How often a venting room's tiles are found again, so a door shut across it leaves the far side out.</summary>
    private static readonly TimeSpan WGBreachScanInterval = TimeSpan.FromSeconds(5);

    /// <summary>How often one breach may write to the admin log.</summary>
    private static readonly TimeSpan WGBreachLogInterval = TimeSpan.FromMinutes(1);

    /// <summary>Every room venting into space, or that recently was, per grid.</summary>
    private readonly Dictionary<EntityUid, List<WGBreach>> _wgBreaches = new();

    private readonly List<EntityUid> _wgBreachGrids = new();
    private readonly List<Entity<AtmosDeviceComponent>> _wgFeeders = new();

    /// <summary>One room open to space.</summary>
    private sealed class WGBreach
    {
        public HashSet<TileAtmosphere> Room = new();

        /// <summary>A tile of the room beside space.</summary>
        public Vector2i Hole;

        public TimeSpan Start;
        public TimeSpan Last;
        public TimeSpan QuietUntil;
        public TimeSpan NextLog;
        public TimeSpan NextScan;
        public bool Looped;
        public bool Alerted;
        public EntityUid Marker;
    }

    /// <summary>
    /// Whether a depressurization from this tile should be skipped because its room keeps refilling into a hole. The
    /// first time, whatever feeds the room air is shut off. The room still leaks through normal gas sharing while skipped.
    /// Public for tests.
    /// </summary>
    public bool WGBreachLooping(EntityUid grid, TileAtmosphere tile)
    {
        var limit = TimeSpan.FromSeconds(_cfg.GetCVar(WGAtmosBreachCVars.LoopSeconds));
        if (limit <= TimeSpan.Zero)
            return false;

        var now = _gameTiming.CurTime;
        var breach = WGGetBreach(grid, tile, now);
        if (now < breach.QuietUntil)
        {
            breach.Last = now;
            return true;
        }

        if (now - breach.Last > WGBreachGap)
            breach.Start = now;
        breach.Last = now;

        if (now - breach.Start < limit)
            return false;

        breach.Start = now;
        breach.QuietUntil = now + WGBreachQuietTime;
        breach.Looped = true;
        WGStopBreach(grid, tile, breach, limit);
        return true;
    }

    /// <summary>
    /// Marks a quieted room's tiles as done this cycle, so its other active tiles don't repeat the search. Gas sharing
    /// between them is untouched.
    /// </summary>
    private void WGMarkEqualized(EntityUid grid, TileAtmosphere tile, int cycleNum)
    {
        if (WGFindBreach(grid, tile) is not { } breach)
            return;

        foreach (var other in breach.Room)
        {
            other.MonstermosInfo.LastCycle = cycleNum;
        }
    }

    /// <summary>
    /// The entity to name in a depressurization's admin log, or null when this breach was logged within the last minute.
    /// </summary>
    private EntityUid? WGBreachToLog(EntityUid grid, TileAtmosphere tile)
    {
        var now = _gameTiming.CurTime;
        var breach = WGGetBreach(grid, tile, now);
        if (now < breach.NextLog)
            return null;

        breach.NextLog = now + WGBreachLogInterval;
        return WGMarkBreach(grid, breach);
    }

    /// <summary>
    /// Shuts off what feeds a looping room. With nothing to shut off the admins are alerted, unless it is an exhaust.
    /// </summary>
    private void WGStopBreach(EntityUid grid, TileAtmosphere tile, WGBreach breach, TimeSpan limit)
    {
        WGFloodRoom(tile, breach.Room, out var hole);
        breach.Hole = hole ?? tile.GridIndices;

        var shut = _cfg.GetCVar(WGAtmosBreachCVars.Shutoff) ? WGShutOffFeeders(grid, breach) : 0;
        var name = ToPrettyString(grid);
        Log.Info($"{name} has vented into space from {breach.Hole} for {limit.TotalMinutes} minutes; shut off {shut} air supplies.");

        if (shut > 0)
        {
            _adminLog.Add(LogType.ExplosiveDepressurization, LogImpact.Medium,
                $"{ToPrettyString(WGMarkBreach(grid, breach)):breach} vented into space for {limit.TotalMinutes} minutes, so {shut} air supplies in the room were shut off");
            return;
        }

        if (breach.Alerted || WGIsExhaust(grid, breach))
            return;

        breach.Alerted = true;
        _wgChat.SendAdminAlert(WGMarkBreach(grid, breach), Loc.GetString("wg-atmos-breach-alert",
            ("grid", name.ToString()), ("x", breach.Hole.X), ("y", breach.Hole.Y),
            ("minutes", Math.Round(limit.TotalMinutes, 1))));
    }

    /// <summary>Takes every device that puts air into the room out of the atmos loop; returns how many.</summary>
    private int WGShutOffFeeders(EntityUid grid, WGBreach breach)
    {
        if (!_atmosQuery.TryComp(grid, out var atmos))
            return 0;

        _wgFeeders.Clear();
        foreach (var device in atmos.AtmosDevices)
        {
            if (WGFeedsRoom(device) && WGInRoom(device, atmos, breach))
                _wgFeeders.Add(device);
        }

        foreach (var device in _wgFeeders)
        {
            _wgDevices.LeaveAtmosphere(device);
            EnsureComp<WGBreachShutoffComponent>(device);
        }

        var count = _wgFeeders.Count;
        _wgFeeders.Clear();
        return count;
    }

    /// <summary>Whether a device is there to fill a room with air.</summary>
    private bool WGFeedsRoom(EntityUid device)
    {
        if (TryComp<GasVentPumpComponent>(device, out var vent))
            return vent.Enabled && vent.PumpDirection == VentPumpDirection.Releasing;

        return HasComp<GasMinerComponent>(device);
    }

    /// <summary>
    /// Whether a breach is gas being dumped overboard on purpose, through a passive vent or an injector. Those are left
    /// running, since an engine or a scrubber line may depend on them.
    /// </summary>
    private bool WGIsExhaust(EntityUid grid, WGBreach breach)
    {
        if (!_atmosQuery.TryComp(grid, out var atmos))
            return false;

        foreach (var device in atmos.AtmosDevices)
        {
            if ((HasComp<GasPassiveVentComponent>(device) || HasComp<GasOutletInjectorComponent>(device))
                && WGInRoom(device, atmos, breach))
                return true;
        }

        return false;
    }

    private bool WGInRoom(EntityUid device, GridAtmosphereComponent atmos, WGBreach breach)
    {
        return atmos.Tiles.TryGetValue(_transformSystem.GetGridTilePositionOrDefault(device), out var tile)
               && breach.Room.Contains(tile);
    }

    /// <summary>
    /// Starts every shut-off device again whose room no longer reaches space, or all of them when shutting off is turned off,
    /// and forgets finished breaches.
    /// </summary>
    public void WGCheckBreaches()
    {
        var on = _cfg.GetCVar(WGAtmosBreachCVars.Shutoff) && _cfg.GetCVar(WGAtmosBreachCVars.LoopSeconds) > 0f;
        var open = new Dictionary<TileAtmosphere, bool>();
        var query = EntityQueryEnumerator<WGBreachShutoffComponent, AtmosDeviceComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var device, out var xform))
        {
            if (!on || !WGRoomOpen((uid, xform), open))
                _wgFeeders.Add((uid, device));
        }

        foreach (var device in _wgFeeders)
        {
            RemComp<WGBreachShutoffComponent>(device);
            _wgDevices.JoinAtmosphere(device);
        }

        _wgFeeders.Clear();
        WGPruneBreaches();
    }

    /// <summary>Whether a device's room reaches space. <paramref name="known"/> keeps the answer for the room's tiles.</summary>
    private bool WGRoomOpen(Entity<TransformComponent> ent, Dictionary<TileAtmosphere, bool> known)
    {
        if (!_atmosQuery.TryComp(ent.Comp.GridUid, out var atmos)
            || !atmos.Tiles.TryGetValue(_transformSystem.GetGridTilePositionOrDefault((ent.Owner, ent.Comp)), out var tile))
            return false;

        if (known.TryGetValue(tile, out var open))
            return open;

        // The whole of it: a hole past where a depressurization stops looking would still drain it.
        var room = new HashSet<TileAtmosphere>();
        WGFloodRoom(tile, room, out var hole, int.MaxValue);
        foreach (var other in room)
        {
            known[other] = hole != null;
        }

        return hole != null;
    }

    /// <summary>The breach whose room holds this tile, found again from the tile's room or made new.</summary>
    private WGBreach WGGetBreach(EntityUid grid, TileAtmosphere tile, TimeSpan now)
    {
        var room = new HashSet<TileAtmosphere>();
        Vector2i? hole;
        if (WGFindBreach(grid, tile) is { } known)
        {
            if (now < known.NextScan)
                return known;

            WGFloodRoom(tile, room, out hole);
            known.Room = room;
            known.Hole = hole ?? known.Hole;
            known.NextScan = now + WGBreachScanInterval;
            return known;
        }

        WGFloodRoom(tile, room, out hole);
        if (!_wgBreaches.TryGetValue(grid, out var breaches))
            _wgBreaches[grid] = breaches = new List<WGBreach>();

        foreach (var other in breaches)
        {
            if (!other.Room.Overlaps(room))
                continue;

            other.Room = room;
            other.Hole = hole ?? other.Hole;
            return other;
        }

        var breach = new WGBreach
        {
            Room = room,
            Hole = hole ?? tile.GridIndices,
            Start = now,
            Last = now,
            NextScan = now + WGBreachScanInterval,
        };
        breaches.Add(breach);
        return breach;
    }

    private WGBreach? WGFindBreach(EntityUid grid, TileAtmosphere tile)
    {
        if (!_wgBreaches.TryGetValue(grid, out var breaches))
            return null;

        foreach (var breach in breaches)
        {
            if (breach.Room.Contains(tile))
                return breach;
        }

        return null;
    }

    /// <summary>
    /// Fills <paramref name="room"/> with the tiles air can reach from here, by default up to as many as a depressurization
    /// reaches.
    /// <paramref name="hole"/> is the first of them found beside space, or null when none is.
    /// </summary>
    private void WGFloodRoom(
        TileAtmosphere start,
        HashSet<TileAtmosphere> room,
        out Vector2i? hole,
        int limit = Atmospherics.MonstermosHardTileLimit)
    {
        hole = null;
        room.Clear();
        room.Add(start);
        var queue = new Queue<TileAtmosphere>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var tile))
        {
            for (var i = 0; i < Atmospherics.Directions; i++)
            {
                if (!tile.AdjacentBits.IsFlagSet((AtmosDirection) (1 << i))
                    || tile.AdjacentTiles[i] is not { Air: not null } other)
                    continue;

                if (other.Space)
                {
                    if (!tile.Space)
                        hole ??= tile.GridIndices;
                    continue;
                }

                // The search can start from the space just outside.
                if (tile.Space)
                    hole ??= other.GridIndices;

                if (room.Count < limit && room.Add(other))
                    queue.Enqueue(other);
            }
        }
    }

    /// <summary>The breach's marker, for an admin to follow to the hole.</summary>
    private EntityUid WGMarkBreach(EntityUid grid, WGBreach breach)
    {
        var hole = _mapSystem.ToCenterCoordinates(grid, breach.Hole);
        if (TerminatingOrDeleted(breach.Marker))
            breach.Marker = SpawnAttachedTo(WGBreachMarker, hole);
        else
            _transformSystem.SetCoordinates(breach.Marker, hole);

        return breach.Marker;
    }

    /// <summary>Drops breaches that ended and are no longer quieted.</summary>
    private void WGPruneBreaches()
    {
        var now = _gameTiming.CurTime;
        _wgBreachGrids.Clear();
        foreach (var (grid, breaches) in _wgBreaches)
        {
            if (TerminatingOrDeleted(grid))
                breaches.Clear();
            else
                breaches.RemoveAll(b => now >= b.QuietUntil && now - b.Last > (b.Looped ? WGBreachMemory : WGBreachGap));

            if (breaches.Count == 0)
                _wgBreachGrids.Add(grid);
        }

        foreach (var grid in _wgBreachGrids)
        {
            _wgBreaches.Remove(grid);
        }
    }
}
