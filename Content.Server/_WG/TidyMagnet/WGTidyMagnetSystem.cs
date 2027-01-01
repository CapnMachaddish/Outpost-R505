using System.Numerics;
using System.Text;
using Content.Server.Administration.Logs;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Item;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Wall;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.Server._WG.TidyMagnet;

/// <summary>
/// Runs tidy magnets. On a slow timer each looks over its area, notes how long every loose item has lain there, and
/// holds the ones that lay long enough with the ore magnet's arc. An item stays where it is until its hold comes due and
/// is then moved in one step, so whatever breaks the hold leaves it on the floor.
/// </summary>
public sealed partial class WGTidyMagnetSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Time between walks of the magnets.</summary>
    private static readonly TimeSpan WalkInterval = TimeSpan.FromSeconds(0.25);

    /// <summary>Time one admin log line covers.</summary>
    private static readonly TimeSpan TallyTime = TimeSpan.FromMinutes(1);

    /// <summary>Items one scan readies, and items it checks for them.</summary>
    private const int MaxReady = 16;
    private const int MaxChecks = 64;

    /// <summary>Items one scan puts to the rules and prices. The rest wait for the next scan.</summary>
    private const int MaxJudged = 16;

    /// <summary>Ready items one walk looks at closely.</summary>
    private const int MaxTries = 4;

    /// <summary>Scans until an item a wall hides is looked at again.</summary>
    private const uint HiddenScans = 6;

    /// <summary>How far an item may shift, in metres, and still count as untouched.</summary>
    private const float MovedDistance = 0.1f;

    /// <summary>How far out of its wall a wall unit looks from.</summary>
    private const float WallOffset = 0.6f;

    private readonly HashSet<Entity<ItemComponent>> _nearby = new();
    private readonly List<(EntityUid Item, WGTidySeen Seen, float Distance)> _waited = new();
    private readonly List<EntityUid> _done = new();

    private TimeSpan _nextWalk;

    /// <summary>Whether a magnet has scanned in this walk. The others wait for the next, so scans never add up in a tick.</summary>
    private bool _scanned;

    /// <summary>Lookups made so far, for tests.</summary>
    internal int Lookups { get; private set; }

    /// <summary>Given the time each walk took, for the benchmark.</summary>
    internal Action<TimeSpan>? Timed;

    private bool _stationOn;
    private bool _hullOn;
    private float _lyingTime;
    private float _wait;
    private float _scanInterval;
    private int _pileLimit;
    private int _laser;
    private float _laserMaxPrice;
    private int _overflow;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTidyMagnetComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGTidyMagnetComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGHullTidyMagnetComponent, MapInitEvent>(OnHullMapInit);
        Subs.CVar(_cfg, WGTidyMagnetCVars.Station, value => _stationOn = value, true);
        Subs.CVar(_cfg, WGTidyMagnetCVars.Hull, value => _hullOn = value, true);
        Subs.CVar(_cfg, WGTidyMagnetCVars.LyingTime, value => _lyingTime = Finite(value), true);
        Subs.CVar(_cfg, WGTidyMagnetCVars.Wait, value => _wait = Finite(value), true);
        Subs.CVar(_cfg, WGTidyMagnetCVars.ScanInterval, value => _scanInterval = Finite(value), true);
        Subs.CVar(_cfg, WGTidyMagnetCVars.PileLimit, value => _pileLimit = value, true);
        Subs.CVar(_cfg, WGTidyMagnetCVars.Overflow, value => _overflow = value, true);
        InitializeRules();
        InitializeUi();
        InitializeStaff();
        // These two change what the rules say, so every verdict is given again.
        Subs.CVar(_cfg, WGTidyMagnetCVars.Laser, value =>
        {
            _laser = value;
            ForgetVerdicts();
        }, true);
        Subs.CVar(_cfg, WGTidyMagnetCVars.LaserMaxPrice, value =>
        {
            _laserMaxPrice = float.IsFinite(value) ? value : -1f;
            ForgetVerdicts();
        }, true);
    }

    private static float Finite(float value)
    {
        return float.IsFinite(value) ? value : 0f;
    }

    /// <summary>Seconds an item has to lie untouched: the server's value, else the magnet's own.</summary>
    private TimeSpan LyingTime(WGTidyMagnetComponent magnet)
    {
        return TimeSpan.FromSeconds(_lyingTime > 0f ? _lyingTime : magnet.Settings.LyingSeconds);
    }

    private TimeSpan Wait(WGTidyMagnetComponent magnet)
    {
        return TimeSpan.FromSeconds(_wait > 0f ? _wait : magnet.Settings.Wait);
    }

    private TimeSpan ScanInterval(WGTidyMagnetComponent magnet)
    {
        return _scanInterval > 0f ? TimeSpan.FromSeconds(Math.Max(_scanInterval, 1f)) : magnet.ScanInterval;
    }

    private int PileLimit(WGTidyMagnetComponent magnet)
    {
        return _pileLimit > 0 ? _pileLimit : magnet.Settings.PileLimit;
    }

    private bool LasersOn(WGTidyMagnetComponent magnet)
    {
        return _laser < 0 ? magnet.Settings.LaserTrash : _laser > 0;
    }

    private bool OverflowOn(WGTidyMagnetComponent magnet)
    {
        return _overflow < 0 ? magnet.Settings.Overflow : _overflow > 0;
    }

    /// <summary>Whether the server's values stand in for something the window sets.</summary>
    private bool ServerSet => _lyingTime > 0f || _wait > 0f || _pileLimit > 0 || _laser >= 0 || _overflow >= 0;

    private void OnMapInit(Entity<WGTidyMagnetComponent> ent, ref MapInitEvent args)
    {
        // Magnets of one map start together, so their first scans are spread over the interval.
        ent.Comp.NextScan = _timing.CurTime + ScanInterval(ent.Comp) * ((ent.Owner.Id % 8 + 1) / 8.0);
    }

    private void OnShutdown(Entity<WGTidyMagnetComponent> ent, ref ComponentShutdown args)
    {
        ReleaseAll(ent.Comp);
        FlushTally(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextWalk)
            return;

        var start = Timed == null ? 0 : Stopwatch.GetTimestamp();
        _nextWalk = now + WalkInterval;
        _scanned = false;
        var query = EntityQueryEnumerator<WGTidyMagnetComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var magnet, out var xform))
        {
            SetStatus((uid, magnet), Step((uid, magnet, xform), CompOrNull<WGHullTidyMagnetComponent>(uid), now));
            if (magnet.Tally.Count > 0 && now >= magnet.TallyEnd)
                FlushTally((uid, magnet));
        }

        ForgetPiles(now);
        Timed?.Invoke(Stopwatch.GetElapsedTime(start));
    }

    /// <summary>One walk's work for a magnet. Returns what it is doing.</summary>
    private WGTidyMagnetStatus Step(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        TimeSpan now)
    {
        var (uid, magnet, xform) = ent;
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return Rest(magnet, WGTidyMagnetStatus.Off);

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        // Speed is noted even while switched off, so a ship that just stopped doesn't count as standing.
        if (hull != null)
            WatchSpeed(hull, gridUid, now);

        if (!xform.Anchored || !(hull == null ? _stationOn : _hullOn))
            return Rest(magnet, WGTidyMagnetStatus.Off);

        if (!this.IsPowered(uid, EntityManager))
            return Rest(magnet, WGTidyMagnetStatus.NoPower);

        // Drawn as soon as there is power, so a hull breached later still counts as inside.
        if (hull != null && hull.MappedGrid != gridUid)
            MapOutside(ent, hull, grid, now);

        if (!magnet.Settings.Enabled && hull?.PassEnd == null)
            return Rest(magnet, hull == null ? WGTidyMagnetStatus.Off : WGTidyMagnetStatus.Ready);

        if (hull != null && HullStop(magnet, hull, xform, now) is { } stop)
            return Rest(magnet, stop);

        if (CheckTarget(ent, grid, now, out var target) is { } trouble)
        {
            // Lying times run on, so the magnet picks up where it was once the target has room again.
            ReleaseAll(magnet);
            magnet.Ready.Clear();
            return trouble;
        }

        var interval = ScanInterval(magnet);
        if (now >= magnet.NextScan && (!_scanned || now >= magnet.NextScan + interval))
        {
            _scanned = true;
            if (hull != null && now >= hull.NextOutside)
                MapOutside(ent, hull, grid, now);

            // With nothing to wait for, half as many looks are enough.
            magnet.NextScan = now + (Scan(ent, hull, grid, target, now) ? interval : interval * 2);
        }

        UpdatePulls(ent, hull, grid, target, now);
        if (magnet.Ready.Count == 0)
        {
            magnet.Trouble = null;
        }
        else if (now >= magnet.NextPickup && magnet.Pulling.Count < magnet.MaxPulls)
        {
            magnet.NextPickup = now + Wait(magnet);
            magnet.Trouble = PickUp(ent, hull, grid, target, now);
        }

        if (magnet.Pulling.Count > 0 || now < magnet.BusyUntil)
            return WGTidyMagnetStatus.Working;

        return magnet.Trouble ?? WGTidyMagnetStatus.Idle;
    }

    /// <summary>Lets everything go and forgets how long it lay.</summary>
    private WGTidyMagnetStatus Rest(WGTidyMagnetComponent magnet, WGTidyMagnetStatus status)
    {
        ReleaseAll(magnet);
        magnet.Ready.Clear();
        magnet.Seen.Clear();
        magnet.Trouble = null;
        return status;
    }

    /// <summary>
    /// Notes what lies in the area and readies, nearest first, what has lain there long enough. Returns whether there is
    /// anything it may still want.
    /// </summary>
    private bool Scan(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        Entity<MapGridComponent> grid, TidyTarget target, TimeSpan now)
    {
        var (uid, magnet, xform) = ent;
        magnet.Ready.Clear();
        magnet.ScanCount++;
        _waited.Clear();
        _bareFloors.Clear();
        var pileSettled = target.Pile == null || LookOverPile(ent, target.Pile, target, now);

        var origin = _transform.GetMapCoordinates(uid, xform);
        var range = AreaRange(magnet.Settings);
        GatherPeople(origin, range + magnet.PeopleRange, hull, grid);

        var lying = LyingTime(magnet);
        var pending = false;
        _nearby.Clear();
        Lookups++;
        // Approximate skips the exact shape test per item; InArea checks the centre.
        _lookup.GetEntitiesInRange(origin, range, _nearby,
            LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate);
        foreach (var (item, _) in _nearby)
        {
            if (!InArea(ent, hull, grid, target, item, out var position))
                continue;

            if (!magnet.Seen.TryGetValue(item, out var seen))
                magnet.Seen[item] = seen = new WGTidySeen { Position = position, Since = now };

            seen.Scan = magnet.ScanCount;
            // Anything that moved, or that somebody stands beside, starts over. What drifts by a hull never lies still.
            if (hull == null && Vector2.DistanceSquared(seen.Position, position) > MovedDistance * MovedDistance ||
                NearPeople(item, magnet.PeopleRange))
            {
                seen.Position = position;
                seen.Since = now;
                seen.Verdict = null;
                seen.LookAgain = 0;
            }

            // Left alone before, and not touched since.
            if (seen.Verdict is { Action: WGTidyAction.Leave })
                continue;

            pending = true;
            if (now - seen.Since >= lying && !magnet.Pulling.ContainsKey(item))
                _waited.Add((item, seen, Vector2.DistanceSquared(position, xform.LocalPosition)));
        }

        _done.Clear();
        foreach (var (item, seen) in magnet.Seen)
        {
            if (seen.Scan != magnet.ScanCount)
                _done.Add(item);
        }

        foreach (var item in _done)
        {
            magnet.Seen.Remove(item);
        }

        _waited.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        var judged = 0;
        for (var i = 0; i < _waited.Count && i < MaxChecks && magnet.Ready.Count < MaxReady; i++)
        {
            var (item, seen, _) = _waited[i];
            if (seen.Verdict == null)
            {
                if (judged++ >= MaxJudged)
                    break;

                seen.Verdict = Judge(magnet, item);
            }

            if (!Wanted(magnet, item, seen.Verdict.Value, target) || seen.LookAgain > magnet.ScanCount)
                continue;

            if (CanSee(ent, hull, item))
                magnet.Ready.Add(item);
            else
                seen.LookAgain = magnet.ScanCount + HiddenScans;
        }

        // A pass by hand is over when nothing is left to wait for.
        if (hull != null && magnet.Ready.Count == 0 && magnet.Pulling.Count == 0 && _waited.Count <= MaxChecks &&
            judged <= MaxJudged && _waited.Count == CountPending(magnet))
            hull.PassEnd = null;

        return pending || !pileSettled;
    }

    /// <summary>Items in the area that no rule has said to leave.</summary>
    private static int CountPending(WGTidyMagnetComponent magnet)
    {
        var count = 0;
        foreach (var seen in magnet.Seen.Values)
        {
            if (seen.Verdict is not { Action: WGTidyAction.Leave })
                count++;
        }

        return count;
    }

    /// <summary>
    /// Destroys or holds the next ready item, or makes room for it on a full pile. Returns what stopped it, or null.
    /// </summary>
    private WGTidyMagnetStatus? PickUp(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        Entity<MapGridComponent> grid, TidyTarget target, TimeSpan now)
    {
        var magnet = ent.Comp1;
        WGTidyMagnetStatus? trouble = null;
        var tries = 0;
        for (var i = 0; i < magnet.Ready.Count && tries < MaxTries; i++)
        {
            var item = magnet.Ready[i];
            if (TerminatingOrDeleted(item) || !magnet.Seen.TryGetValue(item, out var seen) || seen.Verdict is not { } known)
            {
                magnet.Ready.RemoveAt(i--);
                continue;
            }

            // A full pile takes nothing, so what is bound for it isn't looked at until there is room.
            var unit = known.Action == WGTidyAction.Dispose ? FindUnit(ent, grid, target, now) : null;
            var piled = known.Action != WGTidyAction.Laser && unit == null;
            if (piled && target.Pile != null && PileIsFull(magnet, target.Pile))
            {
                if (trouble != null)
                    continue;

                trouble = MakeRoom(ent, grid, target, now);
                if (trouble == null)
                    return null;

                continue;
            }

            tries++;
            if (!StillGood(ent, hull, grid, target, item, out var verdict))
            {
                magnet.Ready.RemoveAt(i--);
                continue;
            }

            if (verdict.Action == WGTidyAction.Laser)
            {
                if (now < magnet.NextLaser)
                    continue;

                magnet.Ready.RemoveAt(i);
                Fire(ent, grid, item, now);
                return trouble;
            }

            if (verdict.Action == WGTidyAction.Dispose && unit != null && UnitTakes(unit.Value, item))
            {
                magnet.Ready.RemoveAt(i);
                Hold(ent, item, WGTidyPurpose.Dispose, now);
                return trouble;
            }

            // The rules changed their mind since the scan; the next one sorts it out.
            if (!piled && verdict.Action != WGTidyAction.Dispose)
            {
                magnet.Ready.RemoveAt(i--);
                continue;
            }

            var room = RoomFor(magnet, target, item);
            if (room == TidyRoom.Full)
            {
                trouble ??= WGTidyMagnetStatus.TargetFull;
                continue;
            }

            magnet.Ready.RemoveAt(i--);
            if (room != TidyRoom.Fits)
                continue;

            Hold(ent, item, WGTidyPurpose.Target, now);
            return trouble;
        }

        return trouble;
    }

    /// <summary>Holds an item, which clients show as the ore magnet's arc.</summary>
    private void Hold(Entity<WGTidyMagnetComponent, TransformComponent> ent, EntityUid item, WGTidyPurpose purpose, TimeSpan now)
    {
        var (uid, magnet, xform) = ent;
        var distance = (_transform.GetMapCoordinates(item).Position - _transform.GetMapCoordinates(uid, xform).Position).Length();
        var end = now + TimeSpan.FromSeconds(magnet.PullTimeBase + distance * magnet.PullTimePerMetre);
        var pulled = EnsureComp<WGOreMagnetPulledComponent>(item);
        pulled.Magnet = uid;
        pulled.Start = now;
        pulled.End = end;
        Dirty(item, pulled);
        magnet.Pulling[item] = new WGTidyHold(end, purpose);
    }

    /// <summary>Delivers the items whose hold came due and lets go of any that were picked up, moved or joined by someone.</summary>
    private void UpdatePulls(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        Entity<MapGridComponent> grid, TidyTarget target, TimeSpan now)
    {
        var magnet = ent.Comp1;
        if (magnet.Pulling.Count == 0)
            return;

        _done.Clear();
        foreach (var (item, hold) in magnet.Pulling)
        {
            if (TerminatingOrDeleted(item) || _container.IsEntityInContainer(item) || now >= hold.End)
                _done.Add(item);
        }

        foreach (var item in _done)
        {
            magnet.Pulling.Remove(item, out var hold);
            if (TerminatingOrDeleted(item))
                continue;

            RemComp<WGOreMagnetPulledComponent>(item);
            if (now < hold.End)
                continue;

            if (hold.Purpose == WGTidyPurpose.Overflow)
            {
                SendOff(ent, grid, target, item, now);
                continue;
            }

            if (!StillGood(ent, hull, grid, target, item, out var verdict))
                continue;

            if (hold.Purpose == WGTidyPurpose.Dispose)
            {
                if (verdict.Action == WGTidyAction.Dispose && FindUnit(ent, grid, target, now) is { } unit &&
                    UnitTakes(unit, item))
                    Deliver(ent, UnitTarget(unit), item, verdict, now);
            }
            else if (verdict.Action != WGTidyAction.Laser && RoomFor(magnet, target, item) == TidyRoom.Fits)
            {
                Deliver(ent, target, item, verdict, now);
            }
        }
    }

    /// <summary>Whether an item readied or held a moment ago may still be moved. Everything is worked out afresh.</summary>
    private bool StillGood(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        Entity<MapGridComponent> grid, TidyTarget target, EntityUid item, out WGTidyVerdict verdict)
    {
        verdict = default;
        var magnet = ent.Comp1;
        if (TerminatingOrDeleted(item) || !InArea(ent, hull, grid, target, item, out var position))
            return false;

        verdict = Judge(magnet, item);
        if (!Wanted(magnet, item, verdict, target) || !CanSee(ent, hull, item))
            return false;

        if (hull == null && magnet.Seen.TryGetValue(item, out var seen) &&
            Vector2.DistanceSquared(seen.Position, position) > MovedDistance * MovedDistance)
            return false;

        GatherPeople(_transform.GetMapCoordinates(item), magnet.PeopleRange + 1f, hull, grid);
        return !NearPeople(item, magnet.PeopleRange);
    }

    /// <summary>Whether the machine has sight of the item, or doesn't need it.</summary>
    private bool CanSee(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull, EntityUid item)
    {
        var (uid, magnet, xform) = ent;
        // A ship's magnet always works through its own hull.
        if (hull != null || magnet.Settings.ThroughWalls)
            return true;

        var origin = _transform.GetMapCoordinates(uid, xform);
        if (HasComp<WallMountComponent>(uid))
        {
            var facing = _transform.GetWorldRotation(xform).RotateVec(-Vector2.UnitY);
            origin = new MapCoordinates(origin.Position + facing * WallOffset, origin.MapId);
        }

        // The state overload with a static lambda avoids allocating a closure per raycast.
        return _examine.InRangeUnOccluded(origin, _transform.GetMapCoordinates(item), 0f, (Magnet: uid, Item: item),
            static (e, s) => e == s.Magnet || e == s.Item);
    }

    private void ReleaseAll(WGTidyMagnetComponent magnet)
    {
        foreach (var item in magnet.Pulling.Keys)
        {
            if (!TerminatingOrDeleted(item))
                RemComp<WGOreMagnetPulledComponent>(item);
        }

        magnet.Pulling.Clear();
    }

    /// <summary>Notes what the magnet is doing: its sprite, its power draw and any open window follow.</summary>
    private void SetStatus(Entity<WGTidyMagnetComponent> ent, WGTidyMagnetStatus status)
    {
        if (ent.Comp.Status == status)
            return;

        ent.Comp.Status = status;
        _appearance.SetData(ent, WGTidyMagnetVisuals.State, status switch
        {
            WGTidyMagnetStatus.Off or WGTidyMagnetStatus.NoPower => WGTidyMagnetLook.Off,
            WGTidyMagnetStatus.Working => WGTidyMagnetLook.Working,
            WGTidyMagnetStatus.TargetFull or WGTidyMagnetStatus.TargetGone or WGTidyMagnetStatus.TargetLocked or
                WGTidyMagnetStatus.PileKept or WGTidyMagnetStatus.NoDisposal => WGTidyMagnetLook.Full,
            _ => WGTidyMagnetLook.Idle,
        });

        if (TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
            receiver.Load = status == WGTidyMagnetStatus.Working ? ent.Comp.WorkingLoad : ent.Comp.IdleLoad;

        UpdateUi(ent);
    }

    private string PrototypeOf(EntityUid item)
    {
        return Prototype(item)?.ID ?? "?";
    }

    /// <summary>Counts an item for the magnet's next admin log line.</summary>
    private void Note(WGTidyMagnetComponent magnet, WGTidyDeed deed, string prototype, TimeSpan now)
    {
        if (magnet.Tally.Count == 0)
            magnet.TallyEnd = now + TallyTime;

        var key = (deed, prototype);
        magnet.Tally[key] = magnet.Tally.GetValueOrDefault(key) + 1;
    }

    /// <summary>Writes what the magnet did in the last minute as one admin log line, counted by prototype.</summary>
    private void FlushTally(Entity<WGTidyMagnetComponent> ent)
    {
        if (ent.Comp.Tally.Count == 0)
            return;

        var line = new StringBuilder();
        foreach (var ((deed, prototype), count) in ent.Comp.Tally)
        {
            if (line.Length > 0)
                line.Append(", ");
            line.Append(deed).Append(' ').Append(count).Append("x ").Append(prototype);
        }

        ent.Comp.Tally.Clear();
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):magnet} tidied up: {line.ToString()}");
    }
}
