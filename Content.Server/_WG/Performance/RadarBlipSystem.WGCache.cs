using Content.Server._WG.Performance;
using Content.Shared._WG.Performance;
using System.Numerics;
using Content.Shared._Mono.Radar;
using Content.Server.GameTicking;

using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Server._Mono.Radar;

public sealed partial class RadarBlipSystem
{
    [Dependency] private IGameTiming _wgTiming = default!;

    /// <summary>An enabled blip and where it is this tick.</summary>
    public readonly record struct WGBlip(EntityUid Uid, RadarBlipComponent Blip, TransformComponent Xform, PhysicsComponent Physics, Vector2 Position)
    {
        /// <summary>The blip in its square.</summary>
        internal WGEntry Entry { get; init; } = default!;
    }

    /// <summary>A blip in a square, with its world position as of tick At and what is sent of it as of tick SentAt.</summary>
    internal sealed class WGEntry(EntityUid uid, RadarBlipComponent blip, TransformComponent xform, PhysicsComponent physics)
    {
        public readonly EntityUid Uid = uid;
        public readonly RadarBlipComponent Blip = blip;
        public readonly TransformComponent Xform = xform;
        public readonly PhysicsComponent Physics = physics;
        public Vector2 Position;
        public GameTick At;

        /// <summary>Set once the blip was filed anew elsewhere, so this entry no longer counts.</summary>
        public bool Dropped;

        public GameTick SentAt;
        public NetEntity Net;
        public NetCoordinates Coordinates;
        public Vector2 Velocity;
        public Angle Rotation;

        /// <summary>Whether it is bolted to its grid, so nothing sent of it changes as the grid moves.</summary>
        public bool Bolted;

        /// <summary>Marks what is sent of a bolted blip: no other blip, nor this one after a change, has the same.</summary>
        public ulong Stamp;
        public EntityUid? BoltedTo;
        public BlipConfig Config;
        public BlipConfig? GridConfig;
    }

    /// <summary>Side of a square, in metres. Most blips are seen from several of these away.</summary>
    private const float WGCellSize = 1024f;

    /// <summary>
    /// Fastest a blip is assumed to move, in metres a second (the fastest shell is 1100, plus the ship firing it).
    /// Squares are reached this much further per second since the sort, so a blip that left its square isn't missed.
    /// </summary>
    private const float WGMaxBlipSpeed = 2500f;

    /// <summary>The blips in one square of a map at the last sort, and the furthest away any of them is seen from.</summary>
    private sealed class WGCell
    {
        public MapId Map;
        public Vector2i Square;
        public Box2 Bounds;
        public float MaxRange;
        public readonly List<WGEntry> Blips = new();
    }

    /// <summary>Blips sorted into squares, and when they last were.</summary>
    private sealed class WGSquares
    {
        public readonly Dictionary<(MapId, Vector2i), WGCell> Index = new();
        public readonly List<WGCell> Cells = new();
        public int Used;
        public GameTick Sorted = GameTick.Zero;
    }

    /// <summary>Blips that move by themselves: rounds, missiles, mobs and loose items. Bolted ones are filed by grid.</summary>
    private readonly WGSquares _wgLoose = new();
    private readonly List<WGBlip> _wgInReach = new();
    private readonly List<WGBlip> _wgOnMap = new();
    private readonly List<Entity<RadarBlipComponent>> _wgNew = new();
    private readonly List<Vector2> _wgSourcePositions = new();

    /// <summary>Whether the squares hold every started blip, so a sort only moves the ones that changed square.</summary>
    private bool _wgIndexBuilt;

    /// <summary>Blips that left their square at this sort, filed again once every square is walked.</summary>
    private readonly List<WGEntry> _wgMoved = new();

    /// <summary>Paused blips, kept out of the squares as a query would, and filed again once unpaused.</summary>
    private readonly List<Entity<RadarBlipComponent>> _wgHeld = new();

    /// <summary>New blips queued with nobody reading the squares; past this the index is dropped and walked anew.</summary>
    private const int WGMaxQueued = 4096;

    /// <summary>Blips put in the report being built, so missile arcs go only with missiles the radar is sent.</summary>
    private readonly HashSet<EntityUid> _wgReported = new();

    /// <summary>Whether any part of a hitscan line passes within <paramref name="range"/> of a source.</summary>
    public static bool WGLineInReach(Vector2 start, Vector2 end, IReadOnlyList<Vector2> sources, float range)
    {
        var squared = range * range;
        var line = end - start;
        var length = line.LengthSquared();
        foreach (var source in sources)
        {
            var along = length > 0f ? Math.Clamp(Vector2.Dot(source - start, line) / length, 0f, 1f) : 0f;
            if ((start + line * along - source).LengthSquared() < squared)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Sorts every blip into squares every <see cref="WGRadarCVars.RebuildTicks"/> ticks. The squares only say roughly
    /// where to look: readers re-check each blip and take its position live (<see cref="WGTryLive"/>). The first sort
    /// walks every blip; later ones re-check the filed blips and move only those that left their square. Bolted blips
    /// are filed by grid instead and go with it (<see cref="WGFileBolted"/>).
    /// </summary>
    private void WGRefreshBlips(bool bolted = true)
    {
        if (_wgIndexBuilt)
        {
            var ticks = WGRebuildTicks();
            if (!WGIndexFresh(_wgLoose.Sorted, ticks))
                WGRefile(_wgLoose);
            if (bolted && !WGIndexFresh(_wgTidied, Math.Max(ticks, WGBoltedTicks())))
                WGTidyBolted();
            WGFileNew();
            return;
        }

        _wgNew.Clear();
        _wgHeld.Clear();
        _wgIndexBuilt = true;
        _wgEntries.Clear();
        _wgBoltedGrids.Clear();
        _wgTidied = _wgTiming.CurTick;
        WGStartSquares(_wgLoose);

        // Disabled blips are kept, so one switched on shows up without waiting for the next sort. One not yet started
        // is left to WGOnBlipStartup, so it isn't filed twice.
        // Paused blips are held back rather than skipped, so they are filed once unpaused without another full walk.
        var query = AllEntityQuery<RadarBlipComponent, TransformComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var blip, out var xform, out var physics))
        {
            if (blip.LifeStage < ComponentLifeStage.Starting)
                continue;

            if (Paused(uid))
                _wgHeld.Add((uid, blip));
            else
                WGFile(new WGEntry(uid, blip, xform, physics));
        }
    }

    /// <summary>Empties a set of squares for a walk of every blip.</summary>
    private void WGStartSquares(WGSquares squares)
    {
        squares.Index.Clear();
        for (var i = 0; i < squares.Used; i++)
        {
            squares.Cells[i].Blips.Clear();
        }

        squares.Used = 0;
        squares.Sorted = _wgTiming.CurTick;
    }

    /// <summary>Whether a blip is bolted to the grid it is on.</summary>
    private static bool WGIsBolted(TransformComponent xform)
    {
        return xform.Anchored && xform.GridUid == xform.ParentUid;
    }

    /// <summary>Ticks between looks at the bolted blips; none to look at them for every answer.</summary>
    private int WGBoltedTicks()
    {
        var seconds = Math.Clamp(_wgCfg.GetCVar(WGRadarCVars.BoltedInterval), 0f, 5f);
        return (int) MathF.Round(seconds * _wgTiming.TickRate);
    }

    private int WGRebuildTicks()
    {
        return Math.Clamp(_wgCfg.GetCVar(WGRadarCVars.RebuildTicks), 1, 30);
    }

    private static Vector2i WGSquareOf(Vector2 position)
    {
        return new Vector2i((int) MathF.Floor(position.X / WGCellSize), (int) MathF.Floor(position.Y / WGCellSize));
    }

    /// <summary>
    /// Re-checks every filed blip: drops the gone, holds back the paused, updates the rest in place and moves those that
    /// left their square or were bolted down or worked loose. Equivalent to walking every blip again, without the query
    /// and the re-filing of each one.
    /// </summary>
    private void WGRefile(WGSquares squares)
    {
        var now = _wgTiming.CurTick;
        squares.Sorted = now;
        for (var i = _wgHeld.Count - 1; i >= 0; i--)
        {
            var (uid, blip) = _wgHeld[i];
            if (blip.LifeStage < ComponentLifeStage.Stopping && Paused(uid))
                continue;

            _wgHeld[i] = _wgHeld[^1];
            _wgHeld.RemoveAt(_wgHeld.Count - 1);
            if (blip.LifeStage < ComponentLifeStage.Stopping)
                _wgNew.Add((uid, blip));
        }

        _wgMoved.Clear();
        for (var c = squares.Used - 1; c >= 0; c--)
        {
            var cell = squares.Cells[c];
            var blips = cell.Blips;
            var maxRange = 0f;
            for (var i = blips.Count - 1; i >= 0; i--)
            {
                var entry = blips[i];
                var gone = WGGone(entry);
                var paused = !gone && Paused(entry.Uid);
                var position = gone || paused ? default : _xform.GetWorldPosition(entry.Xform);
                if (gone || paused || entry.Xform.MapID != cell.Map || WGSquareOf(position) != cell.Square
                    || WGIsBolted(entry.Xform))
                {
                    blips[i] = blips[^1];
                    blips.RemoveAt(blips.Count - 1);
                    if (!gone && !paused)
                    {
                        _wgMoved.Add(entry);
                        continue;
                    }

                    WGForgetEntry(entry);
                    if (paused)
                        _wgHeld.Add((entry.Uid, entry.Blip));
                    continue;
                }

                entry.Position = position;
                entry.At = now;
                maxRange = MathF.Max(maxRange, entry.Blip.MaxDistance);
            }

            cell.MaxRange = maxRange;
            if (blips.Count == 0)
                WGFreeCell(squares, c);
        }

        foreach (var entry in _wgMoved)
        {
            WGFile(entry);
        }

        _wgMoved.Clear();
    }

    /// <summary>Takes an empty square out of the index, swapping the last used square into its slot.</summary>
    private static void WGFreeCell(WGSquares squares, int index)
    {
        var cell = squares.Cells[index];
        squares.Index.Remove((cell.Map, cell.Square));
        var last = squares.Used - 1;
        squares.Cells[index] = squares.Cells[last];
        squares.Cells[last] = cell;
        squares.Used = last;
    }

    /// <summary>Puts a blip in the square it is in now, or with the others bolted to its grid.</summary>
    private void WGFile(WGEntry entry)
    {
        if (_wgEntries.TryGetValue(entry.Uid, out var filed) && filed != entry)
            filed.Dropped = true;
        _wgEntries[entry.Uid] = entry;
        if (WGFileBolted(entry))
            return;

        var xform = entry.Xform;
        var squares = _wgLoose;
        var position = _xform.GetWorldPosition(xform);
        var square = WGSquareOf(position);
        if (!squares.Index.TryGetValue((xform.MapID, square), out var cell))
        {
            if (squares.Used == squares.Cells.Count)
                squares.Cells.Add(new WGCell());

            cell = squares.Cells[squares.Used++];
            cell.Map = xform.MapID;
            cell.Square = square;
            var corner = new Vector2(square.X, square.Y) * WGCellSize;
            cell.Bounds = new Box2(corner, corner + new Vector2(WGCellSize, WGCellSize));
            cell.MaxRange = 0f;
            squares.Index[(xform.MapID, square)] = cell;
        }

        cell.MaxRange = MathF.Max(cell.MaxRange, entry.Blip.MaxDistance);
        entry.Position = position;
        entry.At = _wgTiming.CurTick;
        cell.Blips.Add(entry);
    }

    /// <summary>
    /// Queues a new blip to be filed by the next reader, so a fresh shell isn't left off radar until the next sort.
    /// Filing waits for the reader because whoever added the blip may still be setting its range.
    /// </summary>
    private void WGOnBlipStartup(Entity<RadarBlipComponent> ent, ref ComponentStartup args)
    {
        WGQueue(ent);
    }

    /// <summary>Queues a blip to be filed by the next reader.</summary>
    private void WGQueue(Entity<RadarBlipComponent> ent)
    {
        // Before the first walk there is nothing to add to. With nobody reading for long, the queue would only pile up
        // shells long gone, so the index is dropped and the next reader walks every blip again.
        if (!_wgIndexBuilt)
            return;

        if (_wgNew.Count >= WGMaxQueued)
        {
            _wgIndexBuilt = false;
            _wgNew.Clear();
            return;
        }

        _wgNew.Add(ent);
    }

    /// <summary>Files the blips started since the last read, unless removed again.</summary>
    private void WGFileNew()
    {
        foreach (var (uid, blip) in _wgNew)
        {
            if (!blip.Deleted && TryComp(uid, out PhysicsComponent? physics))
                WGFile(new WGEntry(uid, blip, Transform(uid), physics));
        }

        _wgNew.Clear();
    }

    private bool WGIndexFresh(GameTick sorted, int ticks)
    {
        var now = _wgTiming.CurTick;
        return sorted != GameTick.Zero && now >= sorted && now.Value - sorted.Value < ticks;
    }

    /// <summary>
    /// The blip's current state, or false if it is gone, switched off or on another map since the sort. Its position is
    /// taken once a tick, however many readers ask.
    /// </summary>
    private bool WGTryLive(List<WGEntry> entries, int index, MapId map, out WGBlip live)
    {
        var entry = entries[index];
        live = default;
        if (WGGone(entry) || !entry.Blip.Enabled || entry.Xform.MapID != map)
            return false;

        var now = _wgTiming.CurTick;
        if (entry.At != now)
        {
            entry.Position = _xform.GetWorldPosition(entry.Xform);
            entry.At = now;
        }

        live = new WGBlip(entry.Uid, entry.Blip, entry.Xform, entry.Physics, entry.Position) { Entry = entry };
        return true;
    }

    /// <summary>The enabled blips on a map now. The list is reused by the next call.</summary>
    public List<WGBlip> WGBlipsOnMap(MapId map)
    {
        WGRefreshBlips();
        _wgOnMap.Clear();
        WGAddOnMap(_wgLoose, map);
        WGAddBoltedOnMap(map);
        return _wgOnMap;
    }

    private void WGAddOnMap(WGSquares squares, MapId map)
    {
        for (var i = 0; i < squares.Used; i++)
        {
            var cell = squares.Cells[i];
            if (cell.Map != map)
                continue;

            for (var j = 0; j < cell.Blips.Count; j++)
            {
                if (WGTryLive(cell.Blips, j, map, out var blip))
                    _wgOnMap.Add(blip);
            }
        }
    }

    /// <summary>
    /// The blips on a map that are seen from any of the sources. Squares out of every source's reach are skipped
    /// whole, so a request costs the blips near it, not every blip on the map. The list is reused by the next call.
    /// </summary>
    /// <param name="map">The map the radar is on.</param>
    /// <param name="sources">What the radar sees from.</param>
    /// <param name="bolted">Whether to look at the blips bolted to grids too, or only at what moves by itself.</param>
    public List<WGBlip> WGBlipsInReach(MapId map, List<EntityUid> sources, bool bolted = true)
    {
        WGRefreshBlips(bolted);
        WGNoteSources(sources);
        _wgInReach.Clear();
        WGAddInReach(_wgLoose, map);
        if (bolted)
            WGAddBoltedInReach(map);

        return _wgInReach;
    }

    private void WGAddInReach(WGSquares squares, MapId map)
    {
        // How far a blip may have left its square since the sort.
        var drift = WGMaxBlipSpeed * (float) ((_wgTiming.CurTick.Value - squares.Sorted.Value) * _wgTiming.TickPeriod.TotalSeconds);
        for (var i = 0; i < squares.Used; i++)
        {
            var cell = squares.Cells[i];
            if (cell.Map != map || !WGBoxInReach(cell.Bounds, cell.MaxRange + drift))
                continue;

            for (var j = 0; j < cell.Blips.Count; j++)
            {
                if (WGTryLive(cell.Blips, j, map, out var blip)
                    && WGNearAnySource(blip.Position, blip.Blip.MaxDistance))
                    _wgInReach.Add(blip);
            }
        }
    }

    /// <summary>Whether any source is within reach of a box.</summary>
    private bool WGBoxInReach(Box2 box, float reach)
    {
        var squared = reach * reach;
        foreach (var source in _wgSourcePositions)
        {
            var nearest = Vector2.Clamp(source, box.BottomLeft, box.TopRight);
            if ((source - nearest).LengthSquared() < squared)
                return true;
        }

        return false;
    }

    /// <summary>Takes the radar's source positions once, instead of once per blip.</summary>
    private void WGNoteSources(List<EntityUid> sources)
    {
        _wgSourcePositions.Clear();
        foreach (var source in sources)
        {
            _wgSourcePositions.Add(_xform.GetWorldPosition(source));
        }
    }

    private bool WGNearAnySource(Vector2 position, float range)
    {
        var squared = range * range;
        foreach (var source in _wgSourcePositions)
        {
            if ((source - position).LengthSquared() < squared)
                return true;
        }

        return false;
    }

    private static readonly TimeSpan WGRequestWindow = TimeSpan.FromSeconds(3);

    [Dependency] private GameTicker _wgTicker = default!;

    [Dependency] private IConfigurationManager _wgCfg = default!;

    private readonly Dictionary<ICommonSession, TimeSpan> _wgLastRequest = new();
    private readonly Dictionary<ICommonSession, TimeSpan> _wgNextAnswer = new();
    private readonly List<ICommonSession> _wgStale = new();

    /// <summary>Records that a session is looking at a radar.</summary>
    private void WGNoteRequest(ICommonSession session)
    {
        _wgLastRequest[session] = _wgTiming.CurTime;
    }

    /// <summary>
    /// Whether to answer a session's request now: no more than <see cref="WGRadarCVars.MaxRequestHz"/> a second, in
    /// real time so a slow tick doesn't count against the player. The client's own throttle can't be relied on.
    /// </summary>
    public bool WGTakeRequest(ICommonSession session)
    {
        var interval = TimeSpan.FromSeconds(1.0 / Math.Clamp(_wgCfg.GetCVar(WGRadarCVars.MaxRequestHz), 0.5f, 30f));
        TimeSpan? due = _wgNextAnswer.TryGetValue(session, out var at) ? at : null;
        // Requests are handled on tick boundaries, so one may land up to a tick early.
        if (!WGRequestCap.Take(ref due, _wgTiming.RealTime, interval, _wgTiming.TickPeriod))
            return false;

        _wgNextAnswer[session] = due.GetValueOrDefault();
        return true;
    }

    private readonly List<NetEntity> _wgRemoved = new();

    /// <summary>Notes a blip that went away; recent radar users are told of the tick's removals together.</summary>
    private void WGSendRemoval(NetEntity blip)
    {
        if (_wgTicker.RunLevel == GameRunLevel.PreRoundLobby || _wgLastRequest.Count == 0)
            return;

        _wgRemoved.Add(blip);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_wgRemoved.Count == 0)
            return;

        WGFlushRemovals();
        _wgRemoved.Clear();
    }

    /// <summary>Tells recent radar users which blips are gone; nobody else is drawing them.</summary>
    private void WGFlushRemovals()
    {

        var now = _wgTiming.CurTime;
        var filter = Filter.Empty();
        var any = false;
        _wgStale.Clear();
        foreach (var (session, last) in _wgLastRequest)
        {
            if (now - last > WGRequestWindow || session.Status == SessionStatus.Disconnected)
            {
                _wgStale.Add(session);
                continue;
            }

            filter.AddPlayer(session);
            any = true;
        }

        foreach (var session in _wgStale)
        {
            _wgLastRequest.Remove(session);
            _wgNextAnswer.Remove(session);
            _wgSentGrids.Remove(session);
            _wgLastBolted.Remove(session);
        }

        if (any)
            RaiseNetworkEvent(new WGBlipRemovalBatchEvent(new List<NetEntity>(_wgRemoved)), filter);
    }
}
