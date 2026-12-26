using Content.Server._WG.Numob;
using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Cargo.Systems;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server._WG.Performance;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared.Physics;
using Content.Shared.Repairable;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>Assigns physical repair and cargo jobs to deck crew using normal hands, tools and walking.</summary>
public sealed partial class WGCrewWorkSystem : EntitySystem, IMobJob
{
    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGCrewWorkStage>();

    int IMobJob.Priority => 60;
    MobAbility IMobJob.Requires(EntityUid mob) => MobAbility.Hands | MobAbility.Walks;
    string IMobJob.JobName => JobName;
    MobJobCategory IMobJob.Category => MobJobCategory.Duty;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => Stage(mob).ToString();
    int IMobJob.Revision(EntityUid mob) => _jobs.TryGetValue(mob, out var job) ? job.Id : 0;

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = _jobs.TryGetValue(mob, out var job) ? LegRange(mob, job) : Reach;
        return LegDestination(mob, out goal);
    }

    /// <summary>
    /// How near the leg's end the walk must stop: in front of a hole for a rebuild, near a supply point's spot for a
    /// fetch from it (a corner spot reaches the point only from its centre), else within reach.
    /// </summary>
    private float LegRange(EntityUid mob, Job job)
    {
        if (job.Returning)
            return Reach;

        // A rebuild is done from straight in front of the hole: from an angle the ray to its centre clips the next wall.
        if (job.SrdCoordinates != null)
            return SrdAway(mob, job) ? _items.TakeRange(job.Tool!.Value) : RebuildReach;

        var fetching = job.Tool is { } tool && tool != mob && !_hands.IsHolding(mob, tool, out _);
        if (!fetching && job.Deliver == null)
            return Reach;

        var target = fetching ? job.Tool!.Value : job.Target;
        return TerminatingOrDeleted(target) ? Reach : _items.TakeRange(target);
    }

    /// <summary>A walk out for the job: the worker suits up for EVA unless the leg needs none.</summary>
    void IMobJob.GoalStarted(EntityUid mob)
    {
        if (_jobs.TryGetValue(mob, out var job) && NeedsEva(mob, job) && !_mobEva.Prepare(mob, ensure: true))
        {
            _numob.TraceNote(mob, "work", $"{job.Kind} job given up at the start: not ready for vacuum, {_mobEva.ReadyDetail(mob)}");
            Fail(job, false);
        }
    }

    /// <summary>A path failure belongs to this worker, not the whole order.</summary>
    void IMobJob.GoalUnreachable(EntityUid mob, MobJobFailure failure)
    {
        if (!_jobs.TryGetValue(mob, out var job))
            return;

        // A tool or fuel it found no way to is passed over for a while, so the next search picks another or none.
        if (failure == MobJobFailure.NoPath)
        {
            if (Stage(mob) == WGCrewWorkStage.FetchTool && job.Tool is { } tool && tool != mob)
                _items.RejectUnreachable(mob, tool);
            else if (Stage(mob) == WGCrewWorkStage.Take && job.Deliver != null)
                _items.RejectUnreachable(mob, job.Target);
        }

        Defer(mob, job, failure);
    }

    /// <summary>A failed move can also follow a plan without a path, for example to a wall.</summary>
    void IMobJob.GoalEnded(EntityUid mob, MobJobEnd end)
    {
        if (!_jobs.TryGetValue(mob, out var job))
            return;

        if (end != MobJobEnd.Failed)
        {
            job.FirstFailedMove = null;
            return;
        }

        // A newly spawned wall can precede its navigation mesh. Allow short retries.
        job.FirstFailedMove ??= _timing.CurTime;
        if (_timing.CurTime - job.FirstFailedMove.Value >= FailedMoveGrace)
            Defer(mob, job, MobJobFailure.Blocked);
    }

    private const string JobName = "Work";

    /// <summary>How long an order's given-up targets stay given up before they are tried again.</summary>
    private static readonly TimeSpan SkipForget = TimeSpan.FromSeconds(60);

    /// <summary>Most jobs one group works at once on one grid.</summary>
    private const int ConcurrentJobs = 3;

    /// <summary>How long the whole crew leaves a break nobody found a way to.</summary>
    private static readonly TimeSpan NoPathSkip = TimeSpan.FromMinutes(5);

    /// <summary>Breaks nobody found a way to, and until when the crew leaves them.</summary>
    private readonly Dictionary<EntityCoordinates, TimeSpan> _noPathAt = new();

    /// <summary>
    /// How long the whole crew leaves a break or damaged thing a hand reached but could not work from, as when the ray
    /// to it is cut. Short: a crewmate in the way soon moves.
    /// </summary>
    private static readonly TimeSpan BlockedSkip = TimeSpan.FromSeconds(30);

    /// <summary>How long the board keeps no hands for repair on a ship whose every break is skipped.</summary>
    private static readonly TimeSpan RepairBlockedTime = TimeSpan.FromSeconds(15);

    /// <summary>Ships whose every break is skipped, until when.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _repairBlocked = new();

    /// <summary>Repair blocks in a row per ship: each doubles the wait, up to <see cref="RepairBlockedMax"/>.</summary>
    private readonly Dictionary<EntityUid, int> _repairBlocks = new();

    /// <summary>The longest the board waits before it tries a blocked repair again.</summary>
    private static readonly TimeSpan RepairBlockedMax = TimeSpan.FromMinutes(4);

    /// <summary>Rebuild steps in a row not in reach of the break before it is given up as blocked.</summary>
    private const int NotReadyLimit = 5;

    /// <summary>A rebuild stuck at its last step this long is given up, and the spot skipped by the crew.</summary>
    private static readonly TimeSpan RebuildStall = TimeSpan.FromSeconds(25);

    /// <summary>Damaged things nobody found a way to, and until when the crew leaves them.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _noPathTo = new();

    /// <summary>Capability that lets a crewman take repair and cargo work.</summary>
    private const string WorkSkill = "Maintenance";

    /// <summary>Capability that lets a crewman take repair work only.</summary>
    private const string RepairSkill = "Repair";

    private static int _nextJobId;

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        switch (stage)
        {
            case nameof(WGCrewWorkStage.FetchTool):
                FetchTool(mob);
                break;
            case nameof(WGCrewWorkStage.Mend):
                return MobJobSystem.Until(Mend(mob));
            case nameof(WGCrewWorkStage.Rebuild):
                return MobJobSystem.Until(Rebuild(mob));
            case nameof(WGCrewWorkStage.Take):
                Take(mob);
                break;
            case nameof(WGCrewWorkStage.Unload):
                Unload(mob);
                break;
            case nameof(WGCrewWorkStage.Feed):
                Feed(mob);
                break;
        }

        return HTNOperatorStatus.Finished;
    }

    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;
    [Dependency] private MobHazardSystem _hazard = default!;
    [Dependency] private MobInventorySystem _mobInventory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobEvaSystem _mobEva = default!;
    [Dependency] private WGCrewEvaSystem _crewEva = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private MobNeedSystem _needs = default!;

    private static readonly ProtoId<MobNeedPrototype> MendNeed = "Mend";
    private static readonly ProtoId<MobNeedPrototype> RebuildNeed = "Rebuild";
    private static readonly ProtoId<MobNeedPrototype> RefuelNeed = "Refuel";
    [Dependency] private Robust.Shared.Containers.SharedContainerSystem _containers = default!;
    [Dependency] private WGCrewPlannerSystem _planner = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDockIndexSystem _dockIndex = default!;
    [Dependency] private MobNavigationSystem _navigation = default!;
    [Dependency] private MobJobSystem _mobJobs = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobCapabilitiesSystem _capabilities = default!;
    [Dependency] private WGCrewTaskBoardSystem _board = default!;
    private readonly Dictionary<EntityUid, Job> _jobs = new();
    private bool _tendDue;
    private readonly Dictionary<(EntityUid Grid, string Group), Skipped> _skipped = new();
    private readonly List<EntityUid> _workers = new();
    private readonly List<EntityUid> _noEva = new();
    private readonly List<(EntityUid Item, EntityUid Place)> _lootCandidates = new();
    private float _timer;
    private bool _phased;
    [Dependency] private Robust.Shared.Random.IRobustRandom _random = default!;

    /// <summary>How long a worker may be away from a home grid it is not docked to before the job is dropped.</summary>
    private static readonly TimeSpan StrandedAfter = TimeSpan.FromSeconds(10);

    /// <summary>How long each leg of a job, out to the target and back with the cargo, may take before it is given up.</summary>
    private static readonly TimeSpan LegTime = TimeSpan.FromSeconds(120);

    /// <summary>How long a worker free to work may get no nearer to where it is walking before the target is given up.</summary>
    private static readonly TimeSpan NoProgress = TimeSpan.FromSeconds(10);

    /// <summary>How long walks that fail at once are retried before the job goes to another worker.</summary>
    private static readonly TimeSpan FailedMoveGrace = TimeSpan.FromSeconds(3);

    /// <summary>How close the HTN walks a worker to its destination; the work operator's MoveTo uses InteractRange.</summary>
    private const float Reach = SharedInteractionSystem.InteractionRange;

    /// <summary>How near the hole's centre a rebuild stands: only a tile straight in front of it is that near.</summary>
    private const float RebuildReach = 1.1f;

    /// <summary>Where a worker can stand to reach something: its own tile or one beside it.</summary>
    private static readonly Vector2i[] StandingTiles =
    {
        new(0, 0), new(1, 0), new(-1, 0), new(0, 1), new(0, -1),
    };

    public override void Initialize()
    {
        base.Initialize();
        InitializeStanding();
        InitializeRepair();
        SubscribeLocalEvent<WGCrewComponent, PlayerAttachedEvent>((Entity<WGCrewComponent> ent, ref PlayerAttachedEvent _) => CancelWorker(ent));
        SubscribeLocalEvent<WGCrewComponent, MobTraitsRemovedEvent>((Entity<WGCrewComponent> ent, ref MobTraitsRemovedEvent _) => CancelWorker(ent));
        SubscribeLocalEvent<WGCrewComponent, MobStandDownEvent>((Entity<WGCrewComponent> ent, ref MobStandDownEvent _) => CancelWorker(ent));
        SubscribeLocalEvent<Content.Shared.GameTicking.RoundRestartCleanupEvent>(_ =>
        {
            _jobs.Clear();
            _skipped.Clear();
            _noPathAt.Clear();
            _outsideFailed.Clear();
            _noPathTo.Clear();
            _repairBlocked.Clear();
            _repairBlocks.Clear();
            _looted.Clear();
            _workers.Clear();
            _lootCandidates.Clear();
            _timer = 0;
            _phased = false;
            _standing.Clear();
            _damaged.Clear();
            _hurt.Clear();
            _hurtRead.Clear();
            _srdKnown.Clear();
            ForgetScans();
        });
    }

    /// <summary>Incapacitated or dead workers cannot continue their assigned interaction.</summary>
    public void CancelWorker(EntityUid worker)
    {
        if (_jobs.TryGetValue(worker, out var job))
            EndJob(worker, job);
    }

    /// <summary>Whether the crewman currently holds a work job.</summary>
    public bool HasJob(EntityUid worker) => _jobs.ContainsKey(worker);

    /// <summary>Whether the crewman is on a repair job.</summary>
    public bool OnRepair(EntityUid worker) => _jobs.TryGetValue(worker, out var job) && job.Kind == WGCrewObjectiveKind.Repair;

    /// <summary>How many crewmen are on repair jobs on the ship.</summary>
    public int RepairHands(EntityUid grid)
    {
        var count = 0;
        foreach (var job in _jobs.Values)
        {
            if (job.Grid == grid && job.Kind == WGCrewObjectiveKind.Repair)
                count++;
        }

        return count;
    }

    /// <summary>Whether the ship has standing repair left and room for another hand on it.</summary>
    public bool RepairOpen(EntityUid grid)
    {
        return _standingRepair && _damaged.ContainsKey(grid) && RepairHands(grid) < ConcurrentJobs
               && !(_repairBlocked.TryGetValue(grid, out var until) && _timing.CurTime < until);
    }

    /// <summary>Whether a crewman of this ship repairs at all: able to, on the ship and on no other duty.</summary>
    public bool CouldRepair(EntityUid mob, EntityUid grid)
    {
        return TryComp<WGCrewComponent>(mob, out var crew)
               && (_capabilities.Has(mob, WorkSkill) || _capabilities.Has(mob, RepairSkill))
               && crew.Duty is not (WGCrewDuties.Pilot or WGCrewDuties.Gunnery) && Transform(mob).GridUid == grid
               && (crew.Post?.EntityId ?? grid) == grid && HasSrd(mob, grid);
    }

    private static readonly TimeSpan SrdMemory = TimeSpan.FromSeconds(3);
    private readonly Dictionary<EntityUid, (TimeSpan Until, EntityUid Grid, bool Has)> _srdKnown = new();

    /// <summary>
    /// Whether it carries an SRD, or one lies free on the ship: no break is mended without one. The task board asks for
    /// every hand each second and the answer takes a search of the ship, so it is kept for <see cref="SrdMemory"/>.
    /// </summary>
    private bool HasSrd(EntityUid mob, EntityUid grid)
    {
        var now = _timing.CurTime;
        if (_srdKnown.TryGetValue(mob, out var known) && now < known.Until && known.Grid == grid)
            return known.Has;

        if (_srdKnown.Count > 512)
            _srdKnown.Clear();

        var has = Srd(mob) != null;
        _srdKnown[mob] = (now + SrdMemory, grid, has);
        return has;
    }

    /// <summary>Whether a crewman who <see cref="CouldRepair"/> is free to be handed a standing repair job now.</summary>
    public bool FreeToRepair(EntityUid mob)
    {
        return !_jobs.ContainsKey(mob) && !Engaging(mob) && !_mobJobs.Unsettled(mob);
    }

    /// <summary>Workers collecting cargo remain listed with their ship while visiting the supply grid.</summary>
    public EntityUid? HomeGrid(EntityUid worker)
    {
        if (!_jobs.TryGetValue(worker, out var job))
            return null;
        if (TerminatingOrDeleted(job.Grid) || TerminatingOrDeleted(worker))
        {
            EndJob(worker, job);
            return null;
        }
        return job.Grid;
    }

    /// <summary>Stops assigning work when the corresponding order is cancelled or paused.</summary>
    public void Cancel(EntityUid grid, string group)
    {
        foreach (var (worker, job) in _jobs.ToArray())
        {
            if (job.Grid == grid && job.Group == group)
                EndJob(worker, job);
        }
        _skipped.Remove((grid, group));
        _looted.Remove((grid, group));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_phased)
        {
            _phased = true;
            _timer = _random.NextFloat(); // random phase so the 1 Hz crew sweeps don't share a tick
            _standingTimer = StandingEvery / 2f;
        }
        // The three parts of a sweep each take a tick of their own.
        _timer += frameTime;
        _standingTimer += frameTime;
        if (_standingTimer >= StandingEvery)
        {
            _standingTimer = 0f;
            UpdateStanding();
            return;
        }

        if (_tendDue)
        {
            _tendDue = false;
            TendPower();
            return;
        }

        if (_timer < 1f)
            return;
        _timer = 0;
        _tendDue = true;
        foreach (var (worker, job) in _jobs.ToArray())
        {
            if (KeepAssignment(worker, job) && Validate(worker, job))
            {
                CheckStranded(worker, job);
                if (_jobs.ContainsKey(worker))
                    CheckProgress(worker, job);
            }
        }
        foreach (var (key, skipped) in _skipped.ToArray())
        {
            // Given up on long enough ago: worth another try, as the ship has changed since.
            if (TerminatingOrDeleted(key.Grid) || _timing.CurTime - skipped.Since >= SkipForget)
                _skipped.Remove(key);
            else
                skipped.Entities.RemoveWhere(uid => TerminatingOrDeleted(uid));
        }
        foreach (var key in _looted.Keys.ToArray())
        {
            if (TerminatingOrDeleted(key.Grid))
                _looted.Remove(key);
        }
    }

    /// <summary>Assigns the next job, returning a localized status key suffix or complete.</summary>
    public string Advance(EntityUid grid, string group, WGCrewObjectiveKind kind, EntityUid source)
    {
        ForgetScans();
        var working = 0;
        foreach (var (worker, job) in _jobs.ToArray())
        {
            if (job.Grid != grid || job.Group != group)
                continue;
            if (KeepAssignment(worker, job))
                working++;
        }
        // Several hands work one order side by side, each on a target nobody else holds.
        if (working >= ConcurrentJobs)
            return "working";

        // A raid that has taken enough, run long enough or lost its prey takes what it has and goes.
        LootState? raid = null;
        if (kind == WGCrewObjectiveKind.Loot)
        {
            raid = RaidFor(grid, group);
            if (TerminatingOrDeleted(source) || raid.Taken >= LootLimit || _timing.CurTime - raid.Started >= LootTime)
                return Complete(grid, group);
        }

        _workers.Clear();
        var handsLeft = false;
        var crewQuery = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (crewQuery.MoveNext(out var uid, out var crew, out var xform))
        {
            // Roles grant these (roles.yml): deckhands haul and repair, engineers repair beside them.
            var worksHere = _capabilities.Has(uid, WorkSkill)
                            || kind == WGCrewObjectiveKind.Repair && _capabilities.Has(uid, RepairSkill);
            if (crew.Group != group || !worksHere || !_board.Fit(uid) || HasComp<ActorComponent>(uid))
                continue;
            if (kind == WGCrewObjectiveKind.Repair && !_board.MayTake(uid, WGCrewTask.Repair))
                continue;
            handsLeft = true;
            if (_jobs.ContainsKey(uid))
                continue;
            // Repairs go on through a fight for a hand who sees no hostile. Other work waits for it to end. Any hand
            // but one at the shuttle console or the guns mends.
            var onDuty = kind == WGCrewObjectiveKind.Repair
                ? crew.Duty is not (WGCrewDuties.Pilot or WGCrewDuties.Gunnery)
                : crew.Duty == WGCrewDuties.Guard;
            // One shut in a part of the ship it can't walk out of, such as a dock behind blast doors, is no hand.
            var aboard = xform.GridUid == grid && (crew.Post?.EntityId ?? xform.GridUid) == grid
                         && _planner.Reachable(grid, xform.Coordinates);
            var engaged = kind == WGCrewObjectiveKind.Repair ? Engaging(uid) : _weapons.HasLiveThreat(uid);
            var unsettled = _mobJobs.Unsettled(uid);
            if (aboard && onDuty && !engaged && !unsettled)
                _workers.Add(uid);
            else if (_numob.Tracing && kind == WGCrewObjectiveKind.Repair)
                _numob.TraceNote(uid, "work", $"not a repair hand: aboard {aboard}, duty {crew.Duty}, engaged {engaged}, "
                    + $"unsettled {unsettled}");
        }
        if (_workers.Count == 0)
        {
            if (working > 0)
                return "working";
            if (raid == null)
                return "no-worker";
            // Hands still on the prey are waited for a while; with none left alive the raid is over.
            raid.IdleSince ??= _timing.CurTime;
            return !handsLeft || _timing.CurTime - raid.IdleSince.Value >= LootIdleLimit ? Complete(grid, group) : "no-worker";
        }
        if (raid != null)
            raid.IdleSince = null;

        // A missing tool or a personal path cooldown must not hide a second qualified worker.
        string? pending = null;
        _noEva.Clear();
        if (kind == WGCrewObjectiveKind.Repair && _repairBlocked.TryGetValue(grid, out var blockedUntil)
            && _timing.CurTime < blockedUntil)
            return "work-blocked";
        foreach (var worker in _workers)
        {
            // Asked only: the tank is connected once a job that needs it starts (GoalStarted, Validate).
            var ready = kind == WGCrewObjectiveKind.Loot || _mobEva.CanPrepare(worker);
            var result = TryAssignWork(worker, grid, group, kind, source, raid, ready);
            if (_numob.Tracing)
                _numob.TraceNote(worker, "work", $"try {kind}: {result}, srd {(Srd(worker, false) is { } own ? GetNetEntity(own).Id.ToString() : "none")}, ready {ready}"
                    + (kind == WGCrewObjectiveKind.Repair && Srd(worker, false) == null ? $", {SrdDetail(worker, grid)}" : ""));
            if (result == "working")
            {
                if (kind == WGCrewObjectiveKind.Repair)
                    _repairBlocks.Remove(grid);
                return result;
            }

            if (result == "no-eva")
                _noEva.Add(worker);
            if (result != "complete")
                pending = result;
        }

        if (working > 0)
            return "working";
        // Every break left is skipped: the board stops keeping hands for repair a while.
        if (kind == WGCrewObjectiveKind.Repair && pending == "work-blocked")
        {
            var blocks = _repairBlocks[grid] = Math.Min(_repairBlocks.GetValueOrDefault(grid) + 1, 8);
            var wait = RepairBlockedTime * Math.Pow(2, blocks - 1);
            _repairBlocked[grid] = _timing.CurTime + (wait < RepairBlockedMax ? wait : RepairBlockedMax);
        }
        if (_noEva.Count > 0)
        {
            foreach (var worker in _noEva)
                NoEva(worker);
            return "no-eva";
        }
        return pending ?? Complete(grid, group);
    }

    /// <summary>
    /// The ship's breaks an SRD can rebuild. Vital machines first (<see cref="VitalBreaks"/>), as a ship without power
    /// or a shuttle console is dead in space. Then outside in: the outer hull first, as it vents, then the layers inside
    /// it. Of equal depth, those nearest a shuttle console first: the cockpit is what the crew can least do without.
    /// </summary>
    private List<EntityCoordinates> BreaksByStation(EntityUid grid, EntityUid srd)
    {
        _breaks.Clear();
        _srdShort = false;
        if (!TryComp<ShipRepairToolComponent>(srd, out var tool) || !ToolAllowed(grid, srd))
            return _breaks;

        foreach (var missing in SortedBreaks(grid))
        {
            if (MayRebuild(srd, tool, missing))
                _breaks.Add(missing.At);
        }

        return _breaks;
    }

    /// <summary>
    /// Every break of the ship in the order <see cref="BreaksByStation"/> gives, whatever SRD mends it. Read once per
    /// <see cref="Advance"/>, for all its workers.
    /// </summary>
    private List<ShipBreak> SortedBreaks(EntityUid grid)
    {
        if (_scannedGrid == grid)
            return _scanned;

        _scannedGrid = grid;
        _scanned.Clear();
        _scanned.AddRange(Missing(grid));
        if (_scanned.Count < 2)
            return _scanned;

        _stations.Clear();
        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid && xform.Anchored)
                _stations.Add(xform.LocalPosition);
        }

        VitalBreaks(grid);
        for (var i = 0; i < _scanned.Count; i++)
        {
            var at = _scanned[i].At;
            _scanned[i] = _scanned[i] with
            {
                Vital = IsVital(at),
                Depth = _planner.SpaceDepth(grid, at),
                Distance = StationDistance(at),
            };
        }

        _scanned.Sort(static (a, b) =>
        {
            var vital = b.Vital.CompareTo(a.Vital);
            if (vital != 0)
                return vital;
            var depth = a.Depth.CompareTo(b.Depth);
            return depth != 0 ? depth : a.Distance.CompareTo(b.Distance);
        });

        return _scanned;
    }

    /// <summary>Drops what the last <see cref="Advance"/> read of a ship's breaks and damage, which may have changed since.</summary>
    private void ForgetScans()
    {
        _scannedGrid = null;
        _scanned.Clear();
        _hurtOnGrid = null;
        _hurtOn.Clear();
    }

    private readonly List<ShipBreak> _scanned = new();
    private EntityUid? _scannedGrid;

    /// <summary>
    /// The tiles of the ship's missing vital machines into <see cref="_vital"/>: those that make, store or carry power
    /// (a power supplier or network battery: generators, AME controllers, turbines, SMES, substations, APCs) and
    /// shuttle consoles. The floor under one counts too, as the machine is rebuilt on it.
    /// </summary>
    private void VitalBreaks(EntityUid grid)
    {
        _vital.Clear();
        if (!TryComp<ShipRepairDataComponent>(grid, out var data))
            return;

        foreach (var chunk in data.Chunks.Values)
        {
            foreach (var spec in chunk.Entities.Values)
            {
                if (spec.OriginalEntity is { } original && TryGetEntity(original, out var entity)
                    && entity is { } uid && !TerminatingOrDeleted(uid))
                    continue;
                if (!_prototypes.TryIndex(data.EntityPalette[spec.ProtoIndex], out var prototype)
                    || !prototype.TryComp<PowerSupplierComponent>(out _, Factory)
                    && !prototype.TryComp<PowerNetworkBatteryComponent>(out _, Factory)
                    && !prototype.TryComp<ShuttleConsoleComponent>(out _, Factory))
                    continue;

                _vital.Add(new Vector2i((int) MathF.Floor(spec.LocalPosition.X), (int) MathF.Floor(spec.LocalPosition.Y)));
            }
        }
    }

    private bool IsVital(EntityCoordinates at)
    {
        return _vital.Contains(new Vector2i((int) MathF.Floor(at.Position.X), (int) MathF.Floor(at.Position.Y)));
    }

    private float StationDistance(EntityCoordinates at)
    {
        var nearest = float.MaxValue;
        foreach (var station in _stations)
        {
            nearest = MathF.Min(nearest, (station - at.Position).LengthSquared());
        }

        return nearest;
    }

    private readonly List<EntityCoordinates> _breaks = new();
    private readonly HashSet<Vector2i> _vital = new();
    private readonly Dictionary<string, EntityUid?> _toolsFound = new();
    private readonly List<Vector2> _stations = new();

    private string TryAssignWork(EntityUid mob, EntityUid grid, string group, WGCrewObjectiveKind kind,
        EntityUid source, LootState? raid, bool ready)
    {
        var home = Comp<WGCrewComponent>(mob).Post ?? Transform(mob).Coordinates;
        var skipped = SkippedFor(grid, group, kind);
        var blocked = false;
        if (kind == WGCrewObjectiveKind.Repair)
        {
            // A break in vacuum it can't reach unsuited must not hide one it can mend in good air.
            var noEva = false;
            // Its own SRD, else a crewmate's lying loose or on one who fell, fetched on the way.
            var srd = Srd(mob);
            _srdShort = false;
            foreach (var at in srd is { } device ? BreaksByStation(grid, device) : [])
            {
                if (Rebuilding(at))
                    continue;
                // A break another ship's guns are still hitting waits until they stop.
                if (skipped.Coordinates.Contains(at) || !_errands.MayRetry(mob, (JobName, at)) || _hazard.UnderFire(at))
                {
                    blocked = true;
                    continue;
                }
                if (_noPathAt.TryGetValue(at, out var noPathUntil) && _timing.CurTime < noPathUntil)
                {
                    // No way to it aboard: a suited hand with a jetpack goes round by open space.
                    if (OutsideRoute(mob, grid, at, out var stand, out var door, out var beyond))
                    {
                        if (!ready)
                        {
                            noEva = true;
                            continue;
                        }
                        return Assign(mob, new Job(grid, group, kind, grid, home, srd, _timing.CurTime)
                            {
                                SrdCoordinates = at,
                                Outside = stand,
                                Exit = door,
                                ExitOutside = beyond,
                            })
                            ? "working"
                            : "work-blocked";
                    }
                    blocked = true;
                    continue;
                }
                if (!ready && !SafeToMend(mob, at))
                {
                    noEva = true;
                    continue;
                }
                return Assign(mob, new Job(grid, group, kind, grid, home, srd, _timing.CurTime) { SrdCoordinates = at }) ? "working" : "work-blocked";
            }
            var noTool = false;
            _toolsFound.Clear();
            (EntityUid Target, EntityUid Tool)? mend = null;
            var mendDepth = int.MaxValue;
            foreach (var target in HurtOn(grid))
            {
                if (!TryComp<RepairableComponent>(target, out var repair) || HasComp<MobStateComponent>(target) || Claimed(target))
                    continue;
                var xform = Transform(target);
                if (skipped.Entities.Contains(target) || _mobJobs.Avoids(mob, target)
                    || _noPathTo.TryGetValue(target, out var noPathUntil) && _timing.CurTime < noPathUntil)
                {
                    blocked = true;
                    continue;
                }
                // Outside in: the damaged thing nearest space is mended first. Deeper ones are passed over before
                // the tool search, so the pass costs no more than before.
                var depth = _planner.SpaceDepth(grid, xform.Coordinates);
                if (depth >= mendDepth)
                    continue;
                var tool = FindTool(mob, target, repair);
                if (tool == null)
                {
                    noTool = true;
                    continue;
                }
                if (!ready && !SafeToMend(mob, xform.Coordinates))
                {
                    noEva = true;
                    continue;
                }
                mend = (target, tool.Value);
                mendDepth = depth;
            }
            if (mend is { } chosen)
                return Assign(mob, new Job(grid, group, kind, chosen.Target, home, chosen.Tool, _timing.CurTime))
                    ? "working"
                    : "work-blocked";
            // A break the SRD can't pay for yet stays on the books until it recharges.
            return noEva ? "no-eva" : noTool ? "no-tool" : blocked ? "work-blocked" : _srdShort ? "low-charge" : "complete";
        }

        if (TerminatingOrDeleted(source))
            return "complete";
        // A raid takes a few things worth having and goes; it does not wait on what it gave up on.
        if (raid != null)
        {
            if (FindLoot(source, mob, skipped) is not { } loot)
                return "complete";

            raid.Stash ??= Stash(grid);
            if (raid.Stash.Count > 0)
                home = raid.Stash[raid.Assigned % raid.Stash.Count];
            if (!Assign(mob, new Job(grid, group, kind, loot, home, null, _timing.CurTime)))
                return "work-blocked";
            raid.Assigned++;
            return "working";
        }
        var items = Transform(source).ChildEnumerator;
        while (items.MoveNext(out var item))
        {
            if (Transform(item).Anchored)
                continue;
            var wanted = kind switch
            {
                WGCrewObjectiveKind.Salvage => HasComp<StackComponent>(item),
                _ => HasComp<BallisticAmmoProviderComponent>(item) && !HasComp<GunComponent>(item) && _mobInventory.GetAmmo(item) > 0
                     || TryComp<Content.Shared.Atmos.Components.GasTankComponent>(item, out var tank) && _mobEva.IsUsableSpare(item, tank, breather: mob),
            };
            if (!wanted || Claimed(item) || !HasStandingRoom(item))
                continue;
            if (skipped.Entities.Contains(item) || _mobJobs.Avoids(mob, item))
            {
                blocked = true;
                continue;
            }
            if (!ready)
                return "no-eva";
            return Assign(mob, new Job(grid, group, kind, item, home, null, _timing.CurTime)) ? "working" : "work-blocked";
        }
        return blocked ? "work-blocked" : "complete";
    }

    /// <summary>How many things a looting crew carries off before it has enough.</summary>
    private const int LootLimit = 4;

    /// <summary>How long a raid keeps sending hands out, and how long it waits for one to be free.</summary>
    private static readonly TimeSpan LootTime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan LootIdleLimit = TimeSpan.FromSeconds(30);

    /// <summary>Most things a looter weighs up per trip, since pricing a full locker is not free.</summary>
    private const int LootCandidates = 128;

    /// <summary>Below this nothing is worth a trip; clothing has to be worth a good deal more.</summary>
    private const double LootFloor = 50;
    private const double ClothingFloor = 250;

    /// <summary>How many tiles clear of every docking port loot is put down.</summary>
    private const int StashClearance = 3;

    private static readonly ProtoId<TagPrototype> BedsheetTag = "Bedsheet";
    private static readonly ProtoId<TagPrototype> TrashTag = "Trash";

    private readonly Dictionary<(EntityUid Grid, string Group), LootState> _looted = new();

    private string Complete(EntityUid grid, string group)
    {
        _looted.Remove((grid, group));
        _skipped.Remove((grid, group));
        return "complete";
    }

    /// <summary>
    /// Work is waiting but no hand is ready for EVA: each suits up if its crew does, as a player puts the suit
    /// on before stepping into vacuum, else goes looking for a spare tank.
    /// </summary>
    private string NoEva(EntityUid mob)
    {
        var kit = HasComp<WGCrewSuitUpComponent>(mob) || CompOrNull<WGCrewComponent>(mob)?.VoidKit != null;
        if (kit)
            _crewEva.GiveVoidKit(mob);
        else
            _mobEva.SeekSpare(mob);
        if (_numob.Tracing)
            _numob.TraceNote(mob, "work", $"no-eva: {(kit ? "void kit given" : "seeks a spare")}, then {_mobEva.ReadyDetail(mob)}");
        return "no-eva";
    }

    private LootState RaidFor(EntityUid grid, string group)
    {
        if (!_looted.TryGetValue((grid, group), out var raid))
            _looted[(grid, group)] = raid = new LootState(_timing.CurTime);
        return raid;
    }

    private Skipped SkippedFor(EntityUid grid, string group, WGCrewObjectiveKind kind)
    {
        if (!_skipped.TryGetValue((grid, group), out var skipped) || skipped.Kind != kind)
            _skipped[(grid, group)] = skipped = new Skipped(kind, _timing.CurTime);
        return skipped;
    }

    /// <summary>Allow another worker to try the same job while this one waits.</summary>
    private void Defer(EntityUid worker, Job job, MobJobFailure failure)
    {
        if (_numob.Tracing)
        {
            var leg = LegDestination(worker, out var to) ? to.ToString() : "none";
            _numob.TraceNote(worker, "work", $"{job.Kind} job given up: {failure} at {StageOf(worker, job)}, leg {leg}, "
                + $"tool {(job.Tool is { } tool ? GetNetEntity(tool).Id.ToString() : "none")}");
        }
        if (job.SrdCoordinates is { } at)
        {
            _errands.HoldRetry(worker, (JobName, at), MobJobSystem.Cooldown(failure));
            // No way to the break, or no reach from its end, is the same for any hand: the whole crew leaves it a while.
            if (failure is MobJobFailure.NoPath or MobJobFailure.Blocked)
            {
                // The way round by open space failed too: no hand tries that again for a while.
                if (job.Outside != null)
                {
                    if (_outsideFailed.Count > 256)
                        _outsideFailed.Clear();
                    _outsideFailed[at] = _timing.CurTime + NoPathSkip;
                }
                if (_noPathAt.Count > 256)
                    _noPathAt.Clear();
                _noPathAt[at] = _timing.CurTime + (failure == MobJobFailure.NoPath ? NoPathSkip : BlockedSkip);
            }
        }
        else
        {
            _mobJobs.Unreachable(worker, job.Deliver ?? job.Target, failure);
            // As for a break: no way to the target is no way for any hand.
            if (failure is MobJobFailure.NoPath or MobJobFailure.Blocked && job.Kind == WGCrewObjectiveKind.Repair)
            {
                if (_noPathTo.Count > 256)
                    _noPathTo.Clear();
                _noPathTo[job.Target] = _timing.CurTime + (failure == MobJobFailure.NoPath ? NoPathSkip : BlockedSkip);
            }
        }
        Fail(job, false);
    }

    /// <summary>Ends a job, blacklisting its target for the order when the job failed through no fault of the worker's kit.</summary>
    private void Release(EntityUid worker, Job job)
    {
        if (job.Blame)
        {
            var skipped = SkippedFor(job.Grid, job.Group, job.Kind);
            if (job.SrdCoordinates is { } at)
                skipped.Coordinates.Add(at);
            else
                skipped.Entities.Add(job.Target);
        }
        EndJob(worker, job);
    }

    /// <summary>The single exit for a job: drops carried cargo and switches the welder off.</summary>
    private void EndJob(EntityUid worker, Job job)
    {
        if (!_jobs.TryGetValue(worker, out var current) || current != job)
            return;

        if (_numob.Tracing)
            _numob.TraceNote(worker, "work", $"{job.Kind} job ends at {StageOf(worker, job)}, failed {job.Failed}");
        _jobs.Remove(worker);
        _mobJobs.Invalidate(worker);
        _errands.Release(worker, job.Target, job.Id);
        if (job.SrdCoordinates != null && job.Tool is { } srd)
            _errands.Release(worker, srd, job.Id);
        _mobJobs.ClearProgress(worker, JobName);
        if (TerminatingOrDeleted(worker))
            return;
        if (job.SrdCoordinates != null && job.Tool is { } held && !TerminatingOrDeleted(held) && _mobs.IsAlive(worker))
            StowSrd(worker, held);
        if (job.Returning && !TerminatingOrDeleted(job.Target) && _hands.IsHolding(worker, job.Target, out _))
            _hands.TryDrop(worker, job.Target);
        if (job.Tool is { } tool && !TerminatingOrDeleted(tool) && TryComp<WelderComponent>(tool, out var welder) && welder.Enabled)
            _tools.TurnOff((tool, welder), worker);
    }

    /// <summary>Drops a job whose worker has been off the home grid, with that grid undocked from where they stand, for too long.</summary>
    private void CheckStranded(EntityUid worker, Job job)
    {
        var here = Transform(worker).GridUid;
        // Out in open space for an outside break is where the job takes it.
        if (here == job.Grid || here is { } grid && _navigation.TryNextGrid(grid, job.Grid, out _)
            || here == null && job.Outside != null)
        {
            job.StrandedSince = null;
            return;
        }
        job.StrandedSince ??= _timing.CurTime;
        if (_timing.CurTime - job.StrandedSince.Value >= StrandedAfter)
            EndJob(worker, job);
    }

    /// <summary>
    /// Gives a job up when its worker, free to get on with it, has come no nearer to where it is walking for a while:
    /// stuck against a railing or a table, or with no way there at all. The target is skipped for the next pick.
    /// </summary>
    private void CheckProgress(EntityUid worker, Job job)
    {
        var now = _timing.CurTime;
        var elapsed = now - job.LastCheck;
        job.LastCheck = now;
        if (!_mobJobs.IsWalking(worker, this) || !LegDestination(worker, out var leg))
        {
            _mobJobs.ClearProgress(worker, JobName);
            return;
        }

        job.ActiveTime += elapsed;
        var waypoint = _navigation.Waypoint(worker, leg, Reach);
        var working = waypoint.Equals(leg) && _transform.InRange(Transform(worker).Coordinates, leg, Reach + 0.1f)
                      && CanAct(worker, job, leg);
        if (job.ActiveTime > LegTime || _mobJobs.Stalled(worker, JobName, waypoint, NoProgress, working))
            Defer(worker, job, MobJobFailure.Stalled);
    }

    /// <summary>
    /// Whether the worker reaches the leg's end of a rebuild unobstructed. What still stands on the hole's tile, such
    /// as the grille under a broken window or another directional pane, is what the SRD is used on, so it is no block.
    /// </summary>
    private bool ReachesHole(EntityUid worker, EntityCoordinates hole, EntityCoordinates leg)
    {
        if (_transform.GetGrid(hole) is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return _interaction.InRangeUnobstructed(worker, leg, range: Reach);

        var tile = _maps.TileIndicesFor(grid, map, hole);
        return _interaction.InRangeUnobstructed(worker, leg, range: Reach,
            predicate: other => TryComp(other, out TransformComponent? xform) && xform.Anchored
                                && xform.GridUid == grid && _maps.TileIndicesFor(grid, map, xform.Coordinates) == tile);
    }

    /// <summary>Whether a worker at the end of a leg can act there, as <see cref="Ready"/> requires.</summary>
    private bool CanAct(EntityUid worker, Job job, EntityCoordinates leg)
    {
        if (job.SrdCoordinates is { } hole)
            return ReachesHole(worker, hole, leg);
        if (job.Returning)
            return _interaction.InRangeUnobstructed(worker, leg, range: Reach);
        var target = job.Tool is { } tool && tool != worker && !_hands.IsHolding(worker, tool, out _) ? tool : job.Target;
        return !TerminatingOrDeleted(target) && _interaction.InRangeUnobstructed(worker, Holder(target, worker) ?? target, range: Reach);
    }

    /// <summary>Whether a worker could stand beside something to take it: its own tile or one next to it is clear deck.</summary>
    private bool HasStandingRoom(EntityUid place)
    {
        var xform = Transform(place);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return false;

        var tile = _maps.TileIndicesFor(grid, map, xform.Coordinates);
        foreach (var offset in StandingTiles)
        {
            var at = tile + offset;
            if (_maps.TryGetTileRef(grid, map, at, out var tileRef) && !tileRef.Tile.IsEmpty
                && !_turf.IsTileBlocked(grid, at, CollisionGroup.MobMask, map))
                return true;
        }

        return false;
    }

    /// <summary>
    /// A tool for the repair: one built into it, else the best the need layer finds, carried or to fetch from the
    /// ship. Found once per set of qualities in a pass (<see cref="_toolsFound"/>).
    /// </summary>
    private EntityUid? FindTool(EntityUid mob, EntityUid target, RepairableComponent repair)
    {
        if (repair.Qualities.Any(quality => _tools.HasQuality(mob, quality)))
            return mob;

        var key = string.Join(',', repair.Qualities);
        if (_toolsFound.TryGetValue(key, out var known))
            return known;

        var tool = _needs.TryMeet(mob, MendNeed, target, out var met, skip: item => ToolTaken(item, mob))
            ? met.Item
            : null;
        _toolsFound[key] = tool;
        return tool;
    }

    /// <summary>
    /// Provides the next place to walk to without moving the worker or the cargo: the leg's destination, or on the
    /// way to another grid docked to its, the next step through the docking ports.
    /// </summary>
    public bool Goal(EntityUid mob, out EntityCoordinates coordinates)
    {
        if (!LegDestination(mob, out coordinates))
            return false;
        coordinates = _navigation.Waypoint(mob, coordinates, Reach);
        return true;
    }

    /// <summary>The current leg's destination, or false with the job over or due to end. Changes nothing.</summary>
    private bool LegDestination(EntityUid mob, out EntityCoordinates coordinates)
    {
        coordinates = default;
        if (!_jobs.TryGetValue(mob, out var job) || job.Failed || HasComp<ActorComponent>(mob) || !_mobs.IsAlive(mob)
            || _mobEva.OnErrand(mob) || !OwnsTarget(mob, job)
            || LostCargo(mob, job))
            return false;
        if (job.Returning)
        {
            if (job.Deliver is { } machine)
            {
                if (TerminatingOrDeleted(machine))
                    return false;

                coordinates = Transform(machine).Coordinates;
                return true;
            }

            coordinates = job.Home;
            return true;
        }
        if (job.SrdCoordinates is { } repairCoordinates)
        {
            // A crewmate's SRD is fetched first, from where it lies or the one who fell with it.
            if (SrdAway(mob, job))
            {
                if (TerminatingOrDeleted(job.Tool!.Value))
                    return false;
                repairCoordinates = _items.TakeSpot(job.Tool.Value);
            }
            else if (job.Outside is { } stand)
                repairCoordinates = OutsideLeg(mob, job, stand);
            coordinates = repairCoordinates;
            return true;
        }
        var fetching = job.Tool is { } tool && tool != mob && !_hands.IsHolding(mob, tool, out _);
        var target = fetching ? job.Tool!.Value : job.Target;
        if (TerminatingOrDeleted(target))
            return false;
        // A tool or a machine's fuel is fetched from where a hand reaches it: its locker, the bag it lies in or the one
        // who fell with it. Loot or cargo in a locker or crate is fetched from where the locker stands.
        coordinates = fetching || job.Deliver != null
            ? _items.TakeSpot(target)
            : Transform(Holder(target, mob) ?? target).Coordinates;
        return true;
    }

    /// <summary>Whether the job's leg takes the worker out of breathable air: cargo carried home through good air does not.</summary>
    private bool NeedsEva(EntityUid mob, Job job)
    {
        if (job.Kind == WGCrewObjectiveKind.Loot || job.Deliver != null || job.Returning && InSafeAir(mob))
            return false;
        if (job.Kind != WGCrewObjectiveKind.Repair || job.Outside != null)
            return true;
        if (job.SrdCoordinates is { } at)
            return !SafeToMend(mob, at);
        return TerminatingOrDeleted(job.Target) || !SafeToMend(mob, Transform(job.Target).Coordinates);
    }

    /// <summary>Whether a repair needs no suit: the worker and the spot it mends are both in air it can breathe.</summary>
    private bool SafeToMend(EntityUid mob, EntityCoordinates at)
    {
        if (_mobEva.IsImmune(mob))
            return true;
        return _mobEva.InBreathableAir(mob, 0.1f) && at.EntityId is { Valid: true } grid
            && TryComp<MapGridComponent>(grid, out var map)
            && _mobEva.BreathableAt(mob, grid, _maps.TileIndicesFor(grid, map, at), 0.1f);
    }

    /// <summary>Close invalid assignments before counting workers or checking their progress.</summary>
    private bool KeepAssignment(EntityUid worker, Job job)
    {
        // A hand knocked down or put in a bed lets go at once, so a fit one can take the job.
        if (TerminatingOrDeleted(worker) || TerminatingOrDeleted(job.Grid) || !_board.Fit(worker)
            || HasComp<ActorComponent>(worker) || !OwnsTarget(worker, job))
        {
            EndJob(worker, job);
            return false;
        }

        // A dropped load cannot plan Unload, so the order must skip it here.
        if (!job.Failed && LostCargo(worker, job))
            Fail(job, true);
        if (!job.Failed)
            return true;

        Release(worker, job);
        return false;
    }

    /// <summary>Checks completion and EVA readiness during the periodic sweep.</summary>
    private bool Validate(EntityUid worker, Job job)
    {
        var done = job.Returning
            ? job.Deliver is { } machine && TerminatingOrDeleted(machine)
            : job.SrdCoordinates is { } at
                ? job.Tool is not { } srd || TerminatingOrDeleted(srd) || !StillMissing(job.Grid, srd, at)
                : TerminatingOrDeleted(job.Target)
                  || job.Tool is { } tool && tool != worker && TerminatingOrDeleted(tool);
        if (done)
        {
            EndJob(worker, job);
            return false;
        }

        // A rebuild that never takes, as on a tile the SRD won't build on, ends and the crew leaves the spot.
        if (job.SrdCoordinates is { } stuck && StageOf(worker, job) == WGCrewWorkStage.Rebuild)
        {
            job.RebuildSince ??= _timing.CurTime;
            if (_timing.CurTime - job.RebuildSince >= RebuildStall)
            {
                _numob.TraceNote(worker, "work", $"rebuild at {stuck} stalled {RebuildStall.TotalSeconds:0} s, left by all");
                Defer(worker, job, MobJobFailure.Blocked);
                // After Defer, whose Blocked skip is short: a rebuild that never takes is left the long while.
                _noPathAt[stuck] = _timing.CurTime + NoPathSkip;
                return false;
            }
        }
        else
            job.RebuildSince = null;

        if (!_mobEva.OnErrand(worker) && NeedsEva(worker, job) && !_mobEva.Prepare(worker, ensure: true))
        {
            Fail(job, false);
            Release(worker, job);
            return false;
        }

        return true;
    }

    /// <summary>Rebuilds use coordinates. Other assignments must still own the item or repair target.</summary>
    private bool OwnsTarget(EntityUid worker, Job job)
    {
        return job.Target == job.Grid || !TerminatingOrDeleted(job.Target)
            && _errands.Owns(worker, job.Target, MobClaimPurpose.Transport, job.Id);
    }

    /// <summary>Engineers starting a machine without bringing fuel have nothing to carry.</summary>
    private bool LostCargo(EntityUid worker, Job job)
    {
        return job.Returning && job.Deliver != job.Target && !_hands.IsHolding(worker, job.Target, out _);
    }

    /// <summary>Gives the worker the job and claims what it carries or works on for it until it ends.</summary>
    private bool Assign(EntityUid worker, Job job)
    {
        if (_jobs.ContainsKey(worker) || job.Target != job.Grid
            && !_errands.TryClaim(worker, job.Target, MobClaimPurpose.Transport, revision: job.Id))
            return false;
        // A crewmate's SRD it goes to fetch is its errand, so nobody else sets out for it.
        if (SrdAway(worker, job) && !_errands.TryClaim(worker, job.Tool!.Value, MobClaimPurpose.Transport, revision: job.Id))
            return false;

        _jobs.Add(worker, job);
        _mobJobs.Invalidate(worker);
        return true;
    }

    /// <summary>Whether a worker is already rebuilding the structure at these coordinates.</summary>
    private bool Rebuilding(EntityCoordinates at)
    {
        foreach (var job in _jobs.Values)
        {
            if (job.SrdCoordinates is { } other && MobJobSystem.SamePlace(other, at))
                return true;
        }

        return false;
    }

    /// <summary>The step the crewman's job is at, None with no job to get on with.</summary>
    public WGCrewWorkStage Stage(EntityUid mob)
    {
        return _jobs.TryGetValue(mob, out var job) && !job.Failed ? StageOf(mob, job) : WGCrewWorkStage.None;
    }

    private WGCrewWorkStage StageOf(EntityUid mob, Job job)
    {
        if (job.Deliver != null && job.Returning)
            return WGCrewWorkStage.Feed;
        if (job.SrdCoordinates != null)
            return SrdAway(mob, job) ? WGCrewWorkStage.FetchTool : WGCrewWorkStage.Rebuild;
        if (job.Returning)
            return WGCrewWorkStage.Unload;
        if (job.Tool is not { } tool)
            return WGCrewWorkStage.Take;
        return tool != mob && !_hands.IsHolding(mob, tool, out _) ? WGCrewWorkStage.FetchTool : WGCrewWorkStage.Mend;
    }

    /// <summary>Whether it stands by the break, or by the tile outside it that it is mended from, not at a point on the way.</summary>
    private bool AtBreak(EntityUid mob, Job job)
    {
        return (job.Outside ?? job.SrdCoordinates) is { } spot && _transform.InRange(Transform(mob).Coordinates, spot, Reach);
    }

    /// <summary>
    /// The crewman's job, when it is at this step and it stands at the end of its leg within reach of what the step
    /// is done to. A waypoint on the way is only walked to.
    /// </summary>
    private Job? Ready(EntityUid mob, WGCrewWorkStage stage)
    {
        if (Stage(mob) != stage || !_jobs.TryGetValue(mob, out var job) || !LegDestination(mob, out var destination))
            return null;
        if (!_transform.InRange(Transform(mob).Coordinates, destination, Reach))
            return null;
        // An outside break is mended from open space, not from the airlock on the way out or a turn on the way round.
        if (job.Outside != null && stage == WGCrewWorkStage.Rebuild
            && (Transform(mob).GridUid == job.Grid || !AtBreak(mob, job)))
            return null;
        var target = stage == WGCrewWorkStage.FetchTool ? job.Tool!.Value : job.Target;
        var reached = job.SrdCoordinates is { } hole
            ? ReachesHole(mob, hole, destination)
            : job.Returning
                ? _interaction.InRangeUnobstructed(mob, destination, range: Reach)
                : _interaction.InRangeUnobstructed(mob,
                    stage == WGCrewWorkStage.FetchTool || job.Deliver != null
                        ? _items.ReachPoint(target)
                        : Holder(target, mob) ?? target,
                    range: Reach);
        if (reached)
            return job;

        // At the end of the leg with something between it and it: no step from here does it, so another worker or
        // a later try from another spot takes it. Without the defer every plan would arrive here and do nothing.
        if (_navigation.Waypoint(mob, destination, Reach).Equals(destination))
        {
            if (_numob.Tracing)
                _numob.TraceNote(mob, "repair", $"{stage} blocked at leg end {destination}");
            Defer(mob, job, MobJobFailure.Blocked);
        }

        return null;
    }

    /// <summary>The engineer at the machine: feeds it the fuel it carries and switches it on.</summary>
    public void Feed(EntityUid mob)
    {
        if (Ready(mob, WGCrewWorkStage.Feed) is { Deliver: { } machine } job)
            Tend(mob, job, machine);
    }

    /// <summary>
    /// Uses its SRD on the missing tile or structure as a player does, in hand, every two seconds. False while it is
    /// still missing. The job ends when <see cref="Goal"/> finds it back.
    /// </summary>
    public bool Rebuild(EntityUid mob)
    {
        if (Ready(mob, WGCrewWorkStage.Rebuild) is not { SrdCoordinates: { } at, Tool: { } srd } job)
        {
            // Arrived but not in reach, again and again: the spot is given up as blocked rather than walked to and
            // left every second until the stall check.
            if (_jobs.TryGetValue(mob, out var stuck) && !stuck.Failed && Stage(mob) == WGCrewWorkStage.Rebuild
                && AtBreak(mob, stuck) && ++stuck.NotReady >= NotReadyLimit)
                Defer(mob, stuck, MobJobFailure.Blocked);
            if (_numob.Tracing)
            {
                var off = LegDestination(mob, out var leg) && Transform(mob).Coordinates.TryDistance(EntityManager, leg, out var d)
                    ? $"{d:0.0} tiles off its leg end"
                    : "no leg";
                _numob.TraceNote(mob, "repair", $"rebuild not ready at stage {Stage(mob)}, {off}");
            }
            return true;
        }
        job.NotReady = 0;

        if (_timing.CurTime >= job.NextUse)
        {
            if (!DrawSrd(mob, srd))
            {
                _numob.TraceNote(mob, "repair", "rebuild without the SRD in hand");
                Fail(job, false);
                return true;
            }
            if (_numob.Tracing)
                _numob.TraceNote(mob, "repair", $"rebuild uses {GetNetEntity(srd).Id} at {at}");
            _interaction.InteractUsingRanged(mob, srd, null, at, true);
            job.NextUse = _timing.CurTime + TimeSpan.FromSeconds(2);
        }
        return false;
    }

    /// <summary>Puts the cargo down at home, which ends the job.</summary>
    public void Unload(EntityUid mob)
    {
        if (Ready(mob, WGCrewWorkStage.Unload) is not { } job)
            return;

        if (_hands.TryDrop(mob, job.Target))
            EndJob(mob, job);
        else
            Fail(job, true);
    }

    /// <summary>Picks the repair tool back up, or takes a crewmate's SRD from the deck or the one who fell with it.</summary>
    public void FetchTool(EntityUid mob)
    {
        if (Ready(mob, WGCrewWorkStage.FetchTool) is not { Tool: { } tool } job)
            return;
        if (job.SrdCoordinates == null)
        {
            if (!_items.TryTake(mob, tool))
            {
                _mobJobs.Unreachable(mob, tool, MobJobFailure.Blocked);
                Fail(job, true);
            }
            return;
        }

        if (_items.IsFree(mob, tool))
        {
            // Read before the draw moves it: off a crewmate (alive or fallen) or off the deck.
            var holder = _items.TryGetFallen(tool, out var fallen) ? fallen : (EntityUid?) null;
            var at = _transform.GetMapCoordinates(tool).Position;
            if (DrawSrd(mob, tool))
            {
                if (_numob.Tracing)
                {
                    var from = holder is { } who
                        ? $"{GetNetEntity(who).Id} ({(_board.Fit(who) ? "up" : "fallen")})"
                        : "the deck";
                    _numob.TraceNote(mob, "srd", $"took {GetNetEntity(tool).Id} from {from} at {at.X:0.0},{at.Y:0.0}");
                }

                return;
            }
        }
        _mobJobs.Unreachable(mob, tool, MobJobFailure.Blocked);
        Fail(job, false);
    }

    /// <summary>Works its tool on the damaged thing, a use at a time. False until it is whole, which ends the job.</summary>
    public bool Mend(EntityUid mob)
    {
        if (Ready(mob, WGCrewWorkStage.Mend) is not { Tool: { } tool } job)
            return true;

        if (!TryComp<DamageableComponent>(job.Target, out var damage) || damage.TotalDamage <= 0)
        {
            EndJob(mob, job);
            return true;
        }
        if (_timing.CurTime < job.NextUse)
            return false;
        if (TryComp<WelderComponent>(tool, out var welder) && !welder.Enabled)
            _tools.TurnOn((tool, welder), mob);
        if (tool == mob)
        {
            var use = new InteractUsingEvent(mob, mob, job.Target, Transform(job.Target).Coordinates);
            RaiseLocalEvent(job.Target, use);
        }
        else
        {
            _hands.TrySelect(mob, tool);
            _interaction.InteractUsing(mob, tool, job.Target, Transform(job.Target).Coordinates);
        }
        job.NextUse = _timing.CurTime + TimeSpan.FromSeconds(Comp<RepairableComponent>(job.Target).DoAfterDelay + 2);
        return false;
    }

    /// <summary>Picks the cargo up, out of its locker or crate if it is in one, and turns for home or the machine.</summary>
    public void Take(EntityUid mob)
    {
        if (Ready(mob, WGCrewWorkStage.Take) is not { } job)
            return;

        // Fuel is taken as a player takes it, out of a locker it opens or a bag. A looter rifles lockers and crates:
        // the thing is pulled out before it is picked up.
        if (job.Kind == WGCrewObjectiveKind.Loot && Holder(job.Target, mob) != null
            && _containers.TryGetContainingContainer(job.Target, out var holding))
            _containers.Remove(job.Target, holding);
        if (job.Deliver != null ? !_items.TryTake(mob, job.Target) : !_hands.TryPickupAnyHand(mob, job.Target))
        {
            Fail(job, true);
            return;
        }
        job.Returning = true;
        _mobJobs.Invalidate(mob);
        // The way home has its own time limit.
        job.LastCheck = _timing.CurTime;
        job.ActiveTime = TimeSpan.Zero;
        job.FirstFailedMove = null;
        if (job.Kind == WGCrewObjectiveKind.Loot && _looted.TryGetValue((job.Grid, job.Group), out var raid))
            raid.Taken++;
    }

    /// <summary>The locker, crate or other container an item lies in, unless the worker itself holds it.</summary>
    private EntityUid? Holder(EntityUid item, EntityUid worker)
    {
        return _containers.TryGetContainingContainer(item, out var container) && container.Owner != worker
            ? container.Owner
            : null;
    }

    private bool Claimed(EntityUid item)
    {
        if (_errands.Claimant(item, MobClaimPurpose.Transport) != null)
            return true;
        foreach (var job in _jobs.Values)
        {
            if (job.Target == item)
                return true;
        }

        return false;
    }

    /// <summary>
    /// The most valuable thing aboard a ship worth stealing: loose on the deck or in a locker or crate, not given up
    /// on, and not standing in bad air when the looter is in good air.
    /// </summary>
    private EntityUid? FindLoot(EntityUid source, EntityUid looter, Skipped skipped)
    {
        _lootCandidates.Clear();
        var children = Transform(source).ChildEnumerator;
        while (children.MoveNext(out var child) && _lootCandidates.Count < LootCandidates)
        {
            if (HasComp<Content.Shared.Item.ItemComponent>(child))
            {
                if (!Transform(child).Anchored)
                    _lootCandidates.Add((child, child));
                continue;
            }

            if (!TryComp<Content.Server.Storage.Components.EntityStorageComponent>(child, out var storage))
                continue;

            // A locked or welded crate keeps what is in it.
            if (TryComp<Content.Shared.Lock.LockComponent>(child, out var crateLock) && crateLock.Locked
                || TryComp<WeldableComponent>(child, out var weld) && weld.IsWelded)
                continue;

            foreach (var inside in storage.Contents.ContainedEntities)
            {
                if (_lootCandidates.Count >= LootCandidates)
                    break;
                if (HasComp<Content.Shared.Item.ItemComponent>(inside))
                    _lootCandidates.Add((inside, child));
            }
        }

        var inAir = InSafeAir(looter);
        var worth = new List<(EntityUid Item, EntityUid Place, double Price)>();
        foreach (var (item, place) in _lootCandidates)
        {
            if (Claimed(item) || _mobJobs.Avoids(looter, item) || skipped.Entities.Contains(item) || inAir && !InSafeAir(place))
                continue;
            var price = _pricing.GetPrice(item);
            if (IsClutter(item, price))
                continue;
            worth.Add((item, place, price));
        }

        // The dearest thing it can get to: something walled in or crammed in where nobody can stand is passed over.
        worth.Sort((a, b) => b.Price.CompareTo(a.Price));
        foreach (var (item, place, _) in worth)
        {
            if (HasStandingRoom(place))
                return item;
        }

        return null;
    }

    /// <summary>Bedding, trash, cheap clothes and anything else not worth carrying off.</summary>
    private bool IsClutter(EntityUid item, double price)
    {
        return price < LootFloor || _tags.HasAnyTag(item, BedsheetTag, TrashTag)
            || price < ClothingFloor && HasComp<ClothingComponent>(item);
    }

    /// <summary>Whether the air where something stands can be breathed without a suit, or it is immune to bad air.</summary>
    private bool InSafeAir(EntityUid uid)
    {
        return _mobEva.IsImmune(uid) || _mobEva.InBreathableAir(uid, 0.1f);
    }

    /// <summary>
    /// Where a raid puts its loot down aboard its own ship: the hold, clear of the airlocks, or failing that the open
    /// deck tile farthest from every docking port. Empty on a ship with neither, which keeps the worker's post.
    /// </summary>
    private List<EntityCoordinates> Stash(EntityUid grid)
    {
        var stash = new List<EntityCoordinates>();
        if (!TryComp<MapGridComponent>(grid, out var map))
            return stash;

        var ports = new List<Vector2i>();
        if (_dockIndex.DocksOn(grid) is { } docks)
        {
            foreach (var dock in docks)
                ports.Add(_maps.TileIndicesFor(grid, map, Transform(dock).Coordinates));
        }

        foreach (var tile in _planner.CargoTiles(grid, LootLimit))
        {
            var at = _maps.TileIndicesFor(grid, map, tile);
            if (ports.TrueForAll(port => Chebyshev(port, at) >= StashClearance))
                stash.Add(tile);
        }

        if (stash.Count > 0 || ports.Count == 0)
            return stash;

        // A small ship's hold is by its airlock: take the deck farthest from every port, breathable deck first.
        Vector2i? best = null;
        var bestDistance = -1;
        var bestSafe = false;
        var tiles = _maps.GetAllTiles(grid, map);
        while (tiles.MoveNext(out var tile))
        {
            var at = tile.Value.GridIndices;
            if (_turf.IsTileBlocked(grid, at, CollisionGroup.MobMask, map))
                continue;
            var safe = _planner.IsSafePost(grid, at, map);
            var distance = int.MaxValue;
            foreach (var port in ports)
            {
                distance = Math.Min(distance, Chebyshev(port, at));
            }
            if (bestSafe && !safe || safe == bestSafe && distance <= bestDistance)
                continue;
            best = at;
            bestDistance = distance;
            bestSafe = safe;
        }

        if (best is { } far)
            stash.Add(_maps.GridTileToLocal(grid, map, far));
        return stash;
    }

    private static int Chebyshev(Vector2i a, Vector2i b)
    {
        return Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    /// <summary>Marks a job failed; a blamed failure also keeps the order from picking the same target again.</summary>
    private static void Fail(Job job, bool blame)
    {
        job.Failed = true;
        job.Blame |= blame;
    }

    /// <summary>A raid under way: what it has taken, where it puts things down, and how long it has run.</summary>
    private sealed class LootState(TimeSpan started)
    {
        public readonly TimeSpan Started = started;
        public int Taken;
        public int Assigned;
        public TimeSpan? IdleSince;
        public List<EntityCoordinates>? Stash;
    }

    /// <summary>Targets an order gave up on, so the next pick moves on instead of repeating them.</summary>
    private sealed class Skipped(WGCrewObjectiveKind kind, TimeSpan since)
    {
        public readonly WGCrewObjectiveKind Kind = kind;
        public readonly TimeSpan Since = since;
        public readonly HashSet<EntityCoordinates> Coordinates = new();
        public readonly HashSet<EntityUid> Entities = new();
    }

    private sealed class Job(EntityUid grid, string group, WGCrewObjectiveKind kind, EntityUid target,
        EntityCoordinates home, EntityUid? tool, TimeSpan started)
    {
        /// <summary>The assignment's revision: plans made for an older job are dropped.</summary>
        public readonly int Id = ++_nextJobId;
        public readonly EntityUid Grid = grid;
        public readonly string Group = group;
        public readonly WGCrewObjectiveKind Kind = kind;
        public readonly EntityUid Target = target;
        public readonly EntityUid? Tool = tool;
        public readonly EntityCoordinates Home = home;
        /// <summary>Time actually spent executing this leg, excluding interruptions.</summary>
        public TimeSpan ActiveTime;
        public TimeSpan LastCheck = started;
        public TimeSpan NextUse;
        /// <summary>Rebuild steps in a row that found it not in reach of the break.</summary>
        public int NotReady;

        /// <summary>When the worker reached the rebuild step of this job, for the stall check.</summary>
        public TimeSpan? RebuildSince;
        public TimeSpan? StrandedSince;
        public TimeSpan? FirstFailedMove;
        public EntityCoordinates? SrdCoordinates;

        /// <summary>For a break reached only from space: the open tile beside it that it is mended from.</summary>
        public EntityCoordinates? Outside;

        /// <summary>For an outside break: the hull airlock it goes out through, and the open tile beyond it.</summary>
        public EntityCoordinates? Exit;
        public EntityCoordinates? ExitOutside;

        public bool Returning;
        public bool Failed;
        public bool Blame;

        /// <summary>A machine the cargo is fed to instead of being carried home: the engineer's fuel runs.</summary>
        public EntityUid? Deliver;
    }
}

/// <summary>The step a crewman's work job is at.</summary>
public enum WGCrewWorkStage : byte
{
    /// <summary>No job to get on with.</summary>
    None,

    /// <summary>Getting the repair tool back in hand, or a crewmate's SRD.</summary>
    FetchTool,

    /// <summary>Working the tool on a damaged thing.</summary>
    Mend,

    /// <summary>Rebuilding a missing tile or structure with its SRD.</summary>
    Rebuild,

    /// <summary>Picking the cargo up where it lies.</summary>
    Take,

    /// <summary>Carrying the cargo home to put it down.</summary>
    Unload,

    /// <summary>The engineer at a machine of the ship's plant, with its fuel or just to switch it on.</summary>
    Feed,
}
