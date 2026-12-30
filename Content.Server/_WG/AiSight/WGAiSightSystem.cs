using Content.Server._WG.Cyborgs;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Pinpointer;
using Content.Server.Shuttles.Events;
using Content.Shared._WG.AiSight;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Pinpointer;
using Content.Shared.Power;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationAi;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.AiSight;

/// <summary>
/// Keeps, for each ship with an AI looking round, what its cameras and machines see, and tells the AI's player what
/// changed. .Machines lists the machines and opens their eyes, .People keeps people out of what is sent and turns them into
/// shapes, .Loose does so for an AI without an eye, .Quiet finds the quiet rooms and .Tell lights the eye the AI looks through. Without an AI awake it does nothing.
/// </summary>
public sealed partial class WGAiSightSystem : SharedWGAiSightSystem
{
    /// <summary>How often people are looked at and an AI is told what changed.</summary>
    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(0.25);

    /// <summary>How often the AIs awake are counted, besides whenever a player changes body.</summary>
    private static readonly TimeSpan AwakeInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>How often the world is searched for cameras and people aboard, in one pass for all ships.</summary>
    private static readonly TimeSpan CameraInterval = TimeSpan.FromSeconds(2);

    /// <summary>The same for machines, of which there are more. A new one is on the plan this much later at most.</summary>
    private static readonly TimeSpan MachineInterval = TimeSpan.FromSeconds(10);

    /// <summary>The longest a ship is worked out before what is known of it counts.</summary>
    private static readonly TimeSpan ReadyLimit = TimeSpan.FromSeconds(5);

    /// <summary>Eyes worked out a tick over all ships, in units of a door's eye.</summary>
    private const int WorkBudget = 64;

    /// <summary>Machines and chunks sent at once to an AI that has just woken; the rest follow at the next look.</summary>
    private const int SendAtOnce = 250;

    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGAiAlarmSystem _alarms = default!;

    private readonly Dictionary<EntityUid, ShipSight> _ships = new();
    private readonly HashSet<EntityUid> _awake = new();
    private readonly List<EntityUid> _asleep = new();
    private readonly HashSet<Entity<OccluderComponent>> _occluders = new();
    private List<Entity<MapGridComponent>> _otherShips = new();
    private readonly List<WGAiSightChunk> _chunks = new();

    private EntityQuery<OccluderComponent> _occluderQuery;

    private bool _machinesOn;
    private bool _eyesOn;
    private bool _tellOn;
    private bool _quietOn;
    private TimeSpan _nextAwake;
    private TimeSpan _nextCameras;
    private TimeSpan _nextMachines;

    /// <summary>What is kept for one ship while an AI looks round it.</summary>
    private sealed class ShipSight(EntityUid ship, WGSightMap map)
    {
        public readonly EntityUid Ship = ship;
        public readonly WGSightMap Map = map;
        public readonly Dictionary<EntityUid, Viewer> Viewers = new();
        public TimeSpan NextLook;

        /// <summary>Whether its cameras and machines were found and every eye worked out once. Until then everybody is hidden.</summary>
        public bool Ready;
        public bool Found;

        /// <summary>When it counts as ready even if its eyes never come to rest, so nobody stays hidden for that.</summary>
        public TimeSpan ReadyBy;

        /// <summary>The last nav map change the walls were looked at for.</summary>
        public GameTick WallTick;

        public readonly Dictionary<EntityUid, Machine> Machines = new();
        public readonly List<EntityUid> MachineOrder = new();
        public int NextMachine;
        public readonly HashSet<EntityUid> ChangedMachines = new();
        public readonly List<NetEntity> GoneMachines = new();

        public readonly HashSet<EntityUid> Cameras = new();
        public readonly HashSet<EntityUid> People = new();

        public bool QuietChanged = true;
        public TimeSpan NextQuiet;
        public readonly List<HashSet<Vector2i>> QuietRooms = new();
    }

    /// <summary>An AI looking round, and what its player was told.</summary>
    private sealed class Viewer(ICommonSession session)
    {
        public readonly ICommonSession Session = session;

        /// <summary>Whether the player was told to forget what came before.</summary>
        public bool Started;

        /// <summary>What is still to be sent of what was there when it woke.</summary>
        public readonly Queue<EntityUid> FirstMachines = new();
        public readonly Queue<Vector2i> FirstChunks = new();

        public readonly Dictionary<EntityUid, WGAiShape> Shapes = new();
        public ushort NextShape;

        public EntityUid? Glow;
        public EntityUid? GlowsAt;
    }

    public override void Initialize()
    {
        base.Initialize();
        _occluderQuery = GetEntityQuery<OccluderComponent>();

        SubscribeLocalEvent<EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<OccluderComponent, DoorStateChangedEvent>(OnDoorChanged);
        SubscribeLocalEvent<StationAiOverlayComponent, ComponentStartup>(OnOverlayStartup);
        SubscribeLocalEvent<StationAiVisionComponent, ComponentStartup>(OnCameraStartup);
        SubscribeLocalEvent<StationAiWhitelistComponent, PowerChangedEvent>(OnMachinePower);
        SubscribeLocalEvent<ViewSubscriberAddedEvent>(OnViewAdded);
        SubscribeLocalEvent<ViewSubscriberRemovedEvent>(OnViewRemoved);
        SubscribeLocalEvent<DockEvent>(args => OnBerthed(args.GridAUid, args.GridBUid));
        SubscribeLocalEvent<UndockEvent>(args => OnBerthed(args.GridAUid, args.GridBUid));
        InitializePeople();
        InitializeQuiet();

        Subs.CVar(_cfg, AiSightCVars.Machines, on => Switch(ref _machinesOn, on), true);
        Subs.CVar(_cfg, AiSightCVars.Eyes, on => Switch(ref _eyesOn, on), true);
        Subs.CVar(_cfg, AiSightCVars.Tell, on => Switch(ref _tellOn, on), true);
        Subs.CVar(_cfg, AiSightCVars.Quiet, on => Switch(ref _quietOn, on), true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _ships.Clear();
    }

    /// <summary>
    /// Forgets whatever is being deleted at once. Machines, cameras and people are kept by their entity between looks, so
    /// nothing that asks where one is may find it still listed. A ship or an AI that goes is taken care of in the next tick.
    /// </summary>
    private void OnTerminating(ref EntityTerminatingEvent args)
    {
        if (_ships.Count == 0)
            return;

        var uid = args.Entity.Owner;
        if (_ships.ContainsKey(uid))
            _nextAwake = TimeSpan.Zero;

        foreach (var ship in _ships.Values)
        {
            if (ship.Viewers.ContainsKey(uid))
                _nextAwake = TimeSpan.Zero;

            Lose(ship, uid);
            ship.Cameras.Remove(uid);
            ship.Map.RemoveEye(uid);
            if (ship.People.Remove(uid))
                _unseen.Remove(uid);
        }
    }

    /// <summary>Whether something kept of a ship is still there and on it.</summary>
    private bool IsAboard(ShipSight ship, EntityUid uid) => !TerminatingOrDeleted(uid) && Transform(uid).GridUid == ship.Ship;

    /// <summary>Turns a sense on or off. Everything starts over, so nothing of the old setting is left at a client.</summary>
    private void Switch(ref bool sense, bool on)
    {
        if (sense == on)
            return;

        sense = on;
        _nextAwake = TimeSpan.Zero;
        foreach (var ship in new List<ShipSight>(_ships.Values))
        {
            Sleep(ship);
        }
    }

    /// <summary>The plans are drawn from the ship's nav map, which only stations and bought ships are given.</summary>
    private void OnOverlayStartup(Entity<StationAiOverlayComponent> ent, ref ComponentStartup args)
    {
        if (Transform(ent).GridUid is { } grid)
            _navMap.WGEnsurePlan(grid);
    }

    /// <summary>A door that has finished moving lets sight through, or stops doing so.</summary>
    private void OnDoorChanged(Entity<OccluderComponent> ent, ref DoorStateChangedEvent args)
    {
        if (_ships.Count == 0 || args.State is DoorState.Opening or DoorState.Closing or DoorState.Denying)
            return;

        var xform = Transform(ent);
        if (xform.GridUid is { } grid && _ships.TryGetValue(grid, out var ship) && TryComp<MapGridComponent>(grid, out var map))
            ship.Map.Recheck(WGSightMap.Chunk(_map.LocalToTile(grid, map, xform.Coordinates)));
    }

    /// <summary>The walls of a ship alongside block sight too, so both look again where they touch.</summary>
    private void OnBerthed(EntityUid first, EntityUid second)
    {
        RecheckBeside(first, second);
        RecheckBeside(second, first);
    }

    private void RecheckBeside(EntityUid grid, EntityUid other)
    {
        if (!_ships.TryGetValue(grid, out var ship)
            || TerminatingOrDeleted(grid)
            || TerminatingOrDeleted(other)
            || !TryComp<MapGridComponent>(other, out var hull))
            return;

        var world = _transform.GetWorldMatrix(other).TransformBox(hull.LocalAABB);
        ship.Map.Recheck(_transform.GetInvWorldMatrix(grid).TransformBox(world));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now >= _nextAwake)
        {
            _nextAwake = now + AwakeInterval;
            FindAwake();
            EndFeeds();
        }

        if (_loose.Count > 0 && now >= _nextLoose)
            LookFromCores();

        HideArrived();
        if (_ships.Count == 0)
            return;

        if (now >= _nextMachines)
        {
            _nextMachines = now + MachineInterval;
            FindMachines();
        }

        if (now >= _nextCameras)
        {
            _nextCameras = now + CameraInterval;
            FindCameras();
            FindPeople();
        }

        var budget = WorkBudget;
        foreach (var ship in _ships.Values)
        {
            if (!TryComp<MapGridComponent>(ship.Ship, out var grid))
                continue;

            CheckWalls(ship);
            CheckMachines(ship, grid);
            var look = now >= ship.NextLook;
            if (look)
            {
                ship.NextLook = now + LookInterval;
                UpdateQuiet(ship, now);
                CheckCameras(ship, grid);
            }

            budget = ship.Map.Work(budget);
            ship.Ready |= ship.Found && (ship.Map.Settled || now >= ship.ReadyBy);
            if (look)
                Look(ship, grid);
        }
    }

    /// <summary>
    /// Finds the AIs a player looks out of, in the core rather than in a cyborg, with a core that has an eye and stands on a
    /// ship. Ships without one any more are forgotten.
    /// </summary>
    private void FindAwake()
    {
        _awake.Clear();
        _looseNow.Clear();
        if (_machinesOn || _eyesOn)
        {
            var query = EntityQueryEnumerator<StationAiHeldComponent, ActorComponent, TransformComponent>();
            while (query.MoveNext(out var ai, out _, out var actor, out var xform))
            {
                if (_stationAi.WGLooksFromCore(ai))
                {
                    if (_eyesOn)
                        _looseNow.Add(ai);
                    continue;
                }

                if (xform.GridUid is not { } grid || !_stationAi.TryGetCore(ai, out _))
                    continue;

                _awake.Add(ai);
                Wake(ai, grid, actor.PlayerSession);
            }
        }

        // Before anyone is let go of, so that an AI that loses its eye isn't sent everybody in between.
        UpdateLoose();

        _asleep.Clear();
        foreach (var (grid, ship) in _ships)
        {
            foreach (var ai in new List<EntityUid>(ship.Viewers.Keys))
            {
                if (!_awake.Contains(ai) || Transform(ai).GridUid != grid)
                    Drop(ship, ai);
            }

            if (ship.Viewers.Count == 0)
                _asleep.Add(grid);
        }

        foreach (var grid in _asleep)
        {
            Sleep(_ships[grid]);
        }
    }

    /// <summary>Takes in an AI that has just begun to look round, before anything more is sent to it.</summary>
    private void WakeNow()
    {
        FindAwake();
        FindPeople();
        foreach (var ship in _ships.Values)
        {
            if (!ship.Ready && TryComp<MapGridComponent>(ship.Ship, out var grid))
                LookAtPeople(ship, grid);
        }
    }

    /// <summary>Has every ship looked at in the next tick.</summary>
    private void LookSoon()
    {
        foreach (var ship in _ships.Values)
        {
            ship.NextLook = TimeSpan.Zero;
        }
    }

    private void Wake(EntityUid ai, EntityUid grid, ICommonSession session)
    {
        if (!_ships.TryGetValue(grid, out var ship))
        {
            _navMap.WGEnsurePlan(grid);
            _ships[grid] = ship = new ShipSight(grid, new WGSightMap(chunk => LookAtWalls(grid, chunk)))
            {
                ReadyBy = _timing.CurTime + ReadyLimit,
            };

            // The first search of a new ship doesn't wait for its turn.
            _nextCameras = TimeSpan.Zero;
            _nextMachines = TimeSpan.Zero;
        }

        if (ship.Viewers.TryGetValue(ai, out var viewer))
        {
            if (viewer.Session == session)
                return;

            Drop(ship, ai);
        }

        ship.Viewers[ai] = new Viewer(session);
        if (_eyesOn)
            Blind(ai);
    }

    /// <summary>Stops telling an AI's player anything, and gives them back what was kept from them.</summary>
    private void Drop(ShipSight ship, EntityUid ai)
    {
        if (!ship.Viewers.Remove(ai, out var viewer))
            return;

        Unblind(ai);
        if (viewer.Glow is { } glow)
            QueueDel(glow);

        if (viewer.Started && viewer.Session.Status == SessionStatus.InGame)
            RaiseNetworkEvent(new WGAiSightEvent { Start = true }, viewer.Session);
    }

    private void Sleep(ShipSight ship)
    {
        foreach (var ai in new List<EntityUid>(ship.Viewers.Keys))
        {
            Drop(ship, ai);
        }

        _ships.Remove(ship.Ship);
        ShowEveryone(ship);
    }

    /// <summary>
    /// The tiles of a chunk with something opaque on them, by the rule of <c>StationAiVisionSystem</c>: an enabled occluder on
    /// the ship itself, or on another ship that lies over it, such as a docked one.
    /// </summary>
    private ulong LookAtWalls(EntityUid grid, Vector2i chunk)
    {
        if (!TryComp<BroadphaseComponent>(grid, out var broadphase) || !TryComp<MapGridComponent>(grid, out var map))
            return 0;

        const int size = WGAiSightUnits.ChunkSize;
        var origin = chunk * size;
        var box = new Box2(origin.X, origin.Y, origin.X + size, origin.Y + size).Enlarged(-0.05f);
        _occluders.Clear();
        _lookup.GetLocalEntitiesIntersecting((grid, broadphase), box, _occluders, _occluderQuery, LookupFlags.Static | LookupFlags.Approximate);

        var bits = 0UL;
        foreach (var occluder in _occluders)
        {
            if (!occluder.Comp.Enabled)
                continue;

            var xform = Transform(occluder);
            var bounds = new Box2Rotated(occluder.Comp.LocalBounds.Translated(xform.LocalPosition), xform.LocalRotation, xform.LocalPosition)
                .CalcBoundingBox()
                .Enlarged(-0.05f);
            for (var x = Math.Max(origin.X, (int) MathF.Floor(bounds.Left)); x <= Math.Min(origin.X + size - 1, (int) MathF.Floor(bounds.Right)); x++)
            {
                for (var y = Math.Max(origin.Y, (int) MathF.Floor(bounds.Bottom)); y <= Math.Min(origin.Y + size - 1, (int) MathF.Floor(bounds.Top)); y++)
                {
                    bits |= WGAiSightUnits.Bit(new Vector2i(x, y) - origin);
                }
            }
        }

        var mapId = Transform(grid).MapID;
        if (mapId == MapId.Nullspace)
            return bits;

        var world = _transform.GetWorldMatrix(grid).TransformBox(box);
        _otherShips.Clear();
        _map.FindGridsIntersecting(mapId, world, ref _otherShips, approx: true, includeMap: false);
        foreach (var other in _otherShips)
        {
            if (other.Owner == grid || !TryComp<BroadphaseComponent>(other, out var theirs))
                continue;

            _occluders.Clear();
            _lookup.GetLocalEntitiesIntersecting((other.Owner, theirs),
                _transform.GetInvWorldMatrix(other.Owner).TransformBox(world),
                _occluders,
                _occluderQuery,
                LookupFlags.Static | LookupFlags.Approximate);
            foreach (var occluder in _occluders)
            {
                if (!occluder.Comp.Enabled)
                    continue;

                var tile = _map.WorldToLocal(grid, map, _transform.GetWorldPosition(occluder.Owner)).Floored();
                if (WGSightMap.Chunk(tile) == chunk)
                    bits |= WGAiSightUnits.Bit(tile - origin);
            }
        }

        return bits;
    }

    /// <summary>Looks again at the chunks the nav map says were built on or blown up, and at one more in turn.</summary>
    private void CheckWalls(ShipSight ship)
    {
        ship.Map.RecheckNext();
        if (!TryComp<NavMapComponent>(ship.Ship, out var plan) || plan.WGLastChunkUpdate <= ship.WallTick)
            return;

        var before = ship.WallTick;

        // This tick can still change more, which the next look takes in as well.
        ship.WallTick = _timing.CurTick - 1;
        ship.QuietChanged = true;
        foreach (var (chunk, tiles) in plan.Chunks)
        {
            if (tiles.LastUpdate > before)
                ship.Map.Recheck(chunk);
        }
    }

    /// <summary>Tells each AI's player what changed on their ship since the last look.</summary>
    private void Look(ShipSight ship, MapGridComponent grid)
    {
        // Half worked out, a ship would be sent several times over. People are hidden from the first look on.
        LookAtPeople(ship, grid);
        if (!ship.Ready)
            return;

        _chunks.Clear();
        ship.Map.TakeChanged(_chunks);
        foreach (var (ai, viewer) in ship.Viewers)
        {
            var news = new WGAiSightEvent { Ship = GetNetEntity(ship.Ship) };
            if (viewer.Started)
                AddChanges(ship, news);
            else
                Begin(ship, viewer, news);

            AddFirst(ship, viewer, news);
            AddShapes(ship, ai, viewer, news);
            UpdateTell(ship, ai, viewer);
            if (!news.IsEmpty && viewer.Session.Status == SessionStatus.InGame)
                RaiseNetworkEvent(news, viewer.Session);
        }

        ship.ChangedMachines.Clear();
        ship.GoneMachines.Clear();
    }

    private static void Begin(ShipSight ship, Viewer viewer, WGAiSightEvent news)
    {
        viewer.Started = true;
        news.Start = true;
        foreach (var machine in ship.MachineOrder)
        {
            viewer.FirstMachines.Enqueue(machine);
        }

        foreach (var chunk in ship.Map.Known())
        {
            viewer.FirstChunks.Enqueue(chunk);
        }
    }

    private void AddChanges(ShipSight ship, WGAiSightEvent news)
    {
        news.Chunks.AddRange(_chunks);
        news.GoneMachines.AddRange(ship.GoneMachines);
        foreach (var uid in ship.ChangedMachines)
        {
            if (ship.Machines.TryGetValue(uid, out var machine))
                news.Machines.Add(machine.Told);
        }
    }

    /// <summary>Goes on with what a newly woken AI hasn't been told yet, as it is by now.</summary>
    private static void AddFirst(ShipSight ship, Viewer viewer, WGAiSightEvent news)
    {
        for (var i = 0; i < SendAtOnce && viewer.FirstMachines.TryDequeue(out var uid); i++)
        {
            if (ship.Machines.TryGetValue(uid, out var machine))
                news.Machines.Add(machine.Told);
        }

        for (var i = 0; i < SendAtOnce && viewer.FirstChunks.TryDequeue(out var chunk); i++)
        {
            news.Chunks.Add(ship.Map.Describe(chunk));
        }
    }
}
