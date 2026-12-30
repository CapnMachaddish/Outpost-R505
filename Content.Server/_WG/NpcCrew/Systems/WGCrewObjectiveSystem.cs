using System.Linq;
using System.Numerics;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Mobs.Systems;
using Content.Shared._Mono.Company;
using Content.Shared.NPC.Components;
using Content.Server.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>Runs editable objective queues for each ship and crew group, independently of player proximity.</summary>
public sealed partial class WGCrewObjectiveSystem : EntitySystem
{
    [Dependency] private WGPilotDutySystem _pilots = default!;
    [Dependency] private WGCrewPlannerSystem _planner = default!;
    [Dependency] private WGCrewNumobSystem _crewNumob = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobHazardSystem _hazard = default!;

    /// <summary>Hurt at which a crewman counts as down, as numob's own wait-while-down branch does.</summary>
    private const float DownHurt = 0.99f;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private WGCrewWorkSystem _work = default!;
    [Dependency] private WGCaptainSystem _captains = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Seconds a travel order may take beyond twice the straight flight at cruise speed.</summary>
    private const float TravelSlack = 120f;

    private readonly Dictionary<(EntityUid Grid, string Group), QueueState> _queues = new();
    private float _timer;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPilotDockFailedEvent>(OnDockFailed);
    }

    private void OnDockFailed(ref WGPilotDockFailedEvent ev)
    {
        if (TryComp<WGCrewComponent>(ev.Mob, out var crew)
            && _queues.TryGetValue((ev.Grid, crew.Group), out var state))
        {
            state.Paused = true;
            state.Status = "dock-failed";
        }
    }

    /// <summary>Validates the entire replacement or append before altering the running queue.</summary>
    public bool SetQueue(EntityUid grid, string group, List<WGCrewObjective> objectives, bool append = false)
    {
        if (!IsShip(grid) || Transform(grid).MapUid == null || group.Length > 64 || objectives.Count > 64
            || objectives.Any(item => !Valid(grid, item)))
            return false;
        var key = (grid, group);
        if (!_queues.TryGetValue(key, out var state))
            state = new QueueState();
        if (append && state.Items.Count + objectives.Count > 64)
            return false;
        if (!append)
        {
            HoldCrew(grid, group);
            state = new QueueState();
        }
        state.Items.AddRange(objectives);
        _queues[key] = state;
        UpdateEscort(grid, group, state);
        return true;
    }

    private bool Valid(EntityUid grid, WGCrewObjective item)
    {
        if (!Enum.IsDefined(item.Kind) || !float.IsFinite(item.Range) || item.Range is < 1 or > 5000
            || !float.IsFinite(item.Duration) || item.Duration is < 0 or > 86400
            || !float.IsFinite(item.Position.X) || !float.IsFinite(item.Position.Y))
            return false;
        if (item.Kind is WGCrewObjectiveKind.Hold or WGCrewObjectiveKind.GoTo or WGCrewObjectiveKind.Undock or WGCrewObjectiveKind.Repair)
            return true;
        return item.Target is { } net && TryGetEntity(net, out var target) && target is { } uid && uid != grid
            && IsShip(uid) && Transform(uid).MapUid == Transform(grid).MapUid;
    }

    /// <summary>The raw status of a crew's queue, such as running, dock-failed or target-lost; null without a queue.</summary>
    public string? QueueStatus(EntityUid grid, string group)
    {
        return _queues.TryGetValue((grid, group), out var state) ? state.Status : null;
    }

    /// <summary>A copy of one crew's remaining objectives, without building the whole crew snapshot; false without a queue.</summary>
    public bool TryGetQueue(EntityUid grid, string group, out List<WGCrewObjective> items)
    {
        if (_queues.TryGetValue((grid, group), out var state))
        {
            items = state.Items.ToList();
            return true;
        }

        items = new List<WGCrewObjective>();
        return false;
    }

    /// <summary>Removes every attack on a target without resetting the queue's pause or elapsed state.</summary>
    public bool RemoveAttackTarget(EntityUid grid, string group, EntityUid target)
    {
        if (!_queues.TryGetValue((grid, group), out var state))
            return false;

        var netTarget = GetNetEntity(target);
        var first = state.Items.FindIndex(item =>
            item.Kind == WGCrewObjectiveKind.Attack && item.Target == netTarget);
        if (first < 0)
            return false;

        if (first == 0)
        {
            HoldCrew(grid, group);
            state.Started = false;
            state.Pilot = null;
        }

        state.Items.RemoveAll(item =>
            item.Kind == WGCrewObjectiveKind.Attack && item.Target == netTarget);
        if (first == 0)
            state.Status = state.Paused ? "paused" : state.Items.Count == 0 ? "complete" : "pending";
        UpdateEscort(grid, group, state);
        return true;
    }

    /// <summary>Pauses, resumes or skips the current task without changing later tasks.</summary>
    public void Control(EntityUid grid, string group, WGCrewSetupAction action)
    {
        if (!_queues.TryGetValue((grid, group), out var state))
            return;
        HoldCrew(grid, group);
        state.Started = false;
        state.Pilot = null;
        if (action == WGCrewSetupAction.Skip && state.Items.Count > 0)
        {
            state.Items.RemoveAt(0);
            state.Elapsed = 0;
        }
        state.Paused = action == WGCrewSetupAction.Pause;
        state.Status = state.Paused ? "paused" : "pending";
        UpdateEscort(grid, group, state);
    }

    /// <summary>Cancels queued orders when an admin issues an immediate mission or clears the crew.</summary>
    public void Cancel(EntityUid grid, string group)
    {
        _work.Cancel(grid, group);
        _queues.Remove((grid, group));
        EntityManager.System<WGCrewEscortSystem>().Clear(grid, group);
    }

    /// <summary>Whether an admin explicitly ordered this crew to engage a grid.</summary>
    public bool IsAttackTarget(EntityUid grid, string group, EntityUid target)
    {
        return _queues.TryGetValue((grid, group), out var state) && !state.Paused && state.Items.Count > 0
            && state.Items[0].Kind == WGCrewObjectiveKind.Attack && state.Items[0].Target == GetNetEntity(target);
    }

    /// <summary>Whether any crew of a ship has a running order to attack or raid a grid.</summary>
    public bool HasAttackOrder(EntityUid grid, EntityUid target)
    {
        var net = GetNetEntity(target);
        foreach (var (key, state) in _queues)
        {
            if (key.Grid == grid && !state.Paused && state.Items.Count > 0
                && state.Items[0].Kind is WGCrewObjectiveKind.Attack or WGCrewObjectiveKind.Loot && state.Items[0].Target == net)
                return true;
        }

        return false;
    }

    /// <summary>Whether this crew's running order is a raid on the given grid.</summary>
    public bool IsRaiding(EntityUid grid, string group, EntityUid prey)
    {
        return _queues.TryGetValue((grid, group), out var state) && !state.Paused && state.Items.Count > 0
            && state.Items[0].Kind == WGCrewObjectiveKind.Loot && state.Items[0].Target == GetNetEntity(prey);
    }

    /// <summary>Returns the explicitly assigned attack target while its task is running; a simulated ship only when asked for.</summary>
    public EntityUid? AttackTarget(EntityUid grid, string group, bool simulated = false)
    {
        if (_queues.TryGetValue((grid, group), out var state) && !state.Paused && state.Items.Count > 0
            && state.Items[0].Kind == WGCrewObjectiveKind.Attack && state.Items[0].Target is { } net
            && TryGetEntity(net, out var target) && target is { } uid && !TerminatingOrDeleted(uid)
            && (simulated || !HasComp<WGCrewVirtualShipComponent>(uid)))
            return uid;
        return null;
    }

    private EntityUid? Pilot(EntityUid grid, string group)
    {
        var query = EntityQueryEnumerator<WGCrewComponent, WGPilotDutyComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crew, out _, out var transform))
        {
            if (transform.GridUid == grid && crew.Group == group && crew.Duty == WGCrewDuties.Pilot
                && Able(uid) && !HasComp<ActorComponent>(uid))
                return uid;
        }
        return null;
    }

    /// <summary>Whether a crewman is up and can work a console: alive, conscious and not about to drop.</summary>
    private bool Able(EntityUid uid)
    {
        return _senses.IsFighting(uid, false) && _numob.Hurt(uid) < DownHurt;
    }

    /// <summary>The pilot who flies the ship: the one it has, unless it gave up the shuttle console hurt and a fitter crewman can take it.</summary>
    private EntityUid? Helmsman(EntityUid grid, string group)
    {
        var pilot = Pilot(grid, group);
        if (pilot is { } current && !GaveUpHelm(current))
            return current;

        return Promote(grid, group) ?? pilot;
    }

    /// <summary>
    /// Whether a pilot left the shuttle console hurt past <see cref="WGCrewComponent.RelieveAt"/>, or has been away from it longer
    /// than <see cref="WGCrewComponent.HelmAwayLimit"/>.
    /// </summary>
    private bool GaveUpHelm(EntityUid pilot)
    {
        var crew = Comp<WGCrewComponent>(pilot);
        if (_pilots.IsAtHelm(pilot))
        {
            _helmAway.Remove(pilot);
            _helmSeen.Add(pilot);
            _relievedNoted.Remove(pilot);
            if (_stoodDown.Count > 0)
            {
                foreach (var (old, group) in _stoodDown)
                {
                    if (group == crew.Group || TerminatingOrDeleted(old))
                        _stoodDown.Remove(old);
                }
            }
            return false;
        }

        var now = _timing.CurTime;
        if (!_helmAway.TryGetValue(pilot, out var since))
            _helmAway[pilot] = since = now;

        var hurt = _crewNumob.Relieved((pilot, crew));
        // A pilot who left the shuttle console is replaced at once. One still walking to it gets longer.
        var limit = _helmSeen.Contains(pilot) ? crew.HelmLeftLimit : crew.HelmAwayLimit;
        var gave = hurt || now - since >= limit;
        if (gave && _numob.Tracing && _relievedNoted.Add(pilot))
        {
            _numob.TraceNote(pilot, "helm", hurt
                ? $"left the helm hurt {_numob.Hurt(pilot):0.00}, past RelieveAt"
                : $"away from the helm {(now - since).TotalSeconds:0} s, past its limit");
        }
        else if (!gave)
            _relievedNoted.Remove(pilot);

        return gave;
    }

    /// <summary>When each pilot was first seen away from the shuttle console.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _helmAway = new();

    /// <summary>Pilots seen at the shuttle console since they took it, whose leaving it is a ship left unflown.</summary>
    private readonly HashSet<EntityUid> _helmSeen = new();

    /// <summary>Pilots whose leaving the shuttle console hurt is already in the trace.</summary>
    private readonly HashSet<EntityUid> _relievedNoted = new();

    /// <summary>Pilots stood down for an heir, with their crew group, until someone of that crew reaches the shuttle console.</summary>
    private readonly Dictionary<EntityUid, string> _stoodDown = new();

    /// <summary>Why each ship's shuttle console last went without an heir, so the trace has it once.</summary>
    private readonly Dictionary<EntityUid, string> _noHeirNoted = new();

    /// <summary>Traces once why nobody takes over an empty shuttle console, while the reason stays the same.</summary>
    private void NoteNoHeir(EntityUid grid, string why)
    {
        if (!_numob.Tracing || _noHeirNoted.TryGetValue(grid, out var last) && last == why)
            return;

        _noHeirNoted[grid] = why;
        _numob.TraceEntity(grid, "helm", $"no heir for the helm: {why}");
    }

    private void HoldCrew(EntityUid grid, string group)
    {
        _work.Cancel(grid, group);
        EntityManager.System<WGCrewEscortSystem>().Clear(grid, group);
        if (Pilot(grid, group) is { } pilot)
            _pilots.Hold(pilot);
    }

    private void UpdateEscort(EntityUid grid, string group, QueueState state)
    {
        var escorts = EntityManager.System<WGCrewEscortSystem>();
        // A simulated ship keeps station by its queue alone, and nobody escorts a stand-in.
        if (HasComp<WGCrewVirtualShipComponent>(grid))
        {
            escorts.Clear(grid, group);
            return;
        }
        if (!state.Paused && state.Items.FirstOrDefault() is { Kind: WGCrewObjectiveKind.Escort, Target: { } net }
            && TryGetEntity(net, out var target) && target is { } leader)
            escorts.SetEscort(grid, group, leader);
        else
            escorts.Clear(grid, group);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _timer += frameTime;
        if (_timer < 0.5f)
            return;
        var elapsed = _timer;
        _timer = 0;
        foreach (var (key, state) in _queues.ToArray())
        {
            var (grid, group) = key;
            if (TerminatingOrDeleted(grid))
            {
                _queues.Remove(key);
                continue;
            }
            // A simulated ship flies its queue as a point; it has no pilot to wait on.
            if (TryComp<WGCrewVirtualShipComponent>(grid, out var simulated))
            {
                StepVirtual((grid, simulated), state, elapsed);
                continue;
            }
            // In stasis the pilot is paused. Wait before assigning a replacement or advancing orders.
            if (_stasis.IsAsleep(grid))
                continue;
            // A ship with no orders still needs someone at the shuttle console.
            if (state.Paused || state.Items.Count == 0)
            {
                Helmsman(grid, group);
                continue;
            }
            // A ship that cloaks is lost to the crew sent after it, pilot at the shuttle console or not. While the captain is
            // evading, the course it means to restore is left alone and the attack ends once it hands back.
            if (state.Items[0] is { Kind: WGCrewObjectiveKind.Attack, Target: { } hunted }
                && TryGetEntity(hunted, out var huntedShip) && EntityManager.System<WGCrewStealthSystem>().ShipUnseen(huntedShip.Value)
                && !(Pilot(grid, group) is { } helmsman && _captains.IsCourseSuspended(helmsman)))
            {
                if (state.Started && state.Pilot is { } chasing && !TerminatingOrDeleted(chasing))
                    _pilots.Hold(chasing);
                state.Items.RemoveAt(0);
                state.Started = false;
                state.Elapsed = 0;
                state.Status = state.Items.Count == 0 ? "complete" : "pending";
                continue;
            }
            if (Helmsman(grid, group) is not { } pilot)
            {
                state.Status = CrewAway(grid, group) ? "pilot-away" : "no-pilot";
                state.Started = false;
                continue;
            }
            // The captain owns the orders until all-clear; a target lost meanwhile is handled afterwards.
            if (_captains.IsCourseSuspended(pilot))
            {
                state.Status = "evading";
                state.Evaded = true;
                continue;
            }
            var item = state.Items[0];
            if (!Valid(grid, item))
            {
                HoldCrew(grid, group);
                state.Paused = true;
                state.Status = "target-lost";
                continue;
            }
            if (state.Evaded)
            {
                state.Evaded = false;
                // The restored course doesn't redo an arrival or docking undone by the evasion; fly the task again.
                if (item.Kind is WGCrewObjectiveKind.GoTo or WGCrewObjectiveKind.Dock or WGCrewObjectiveKind.Undock
                    or WGCrewObjectiveKind.Retreat or WGCrewObjectiveKind.Resupply or WGCrewObjectiveKind.Salvage or WGCrewObjectiveKind.Loot)
                    state.Started = false;
            }
            var target = item.Target is { } net ? GetEntity(net) : EntityUid.Invalid;
            // A target still simulated is only a point: the ship flies at it until it is spawned and the task starts over.
            if (target.IsValid() && HasComp<WGCrewVirtualShipComponent>(target))
            {
                if (!state.Started || state.Pilot != pilot)
                {
                    _pilots.GoTo(pilot, new List<EntityCoordinates> { new(Transform(grid).MapUid!.Value, ShipCentre(target)) });
                    state.Started = true;
                    state.Pilot = pilot;
                }
                state.Status = "running";
                continue;
            }
            var travels = item.Kind is WGCrewObjectiveKind.GoTo or WGCrewObjectiveKind.Undock or WGCrewObjectiveKind.Retreat;
            if (!state.Started || state.Pilot != pilot)
            {
                Start(pilot, grid, target, item);
                state.Started = true;
                state.Pilot = pilot;
                state.Status = "running";
                if (travels)
                {
                    state.Elapsed = 0;
                    state.Budget = TravelBudget(pilot, grid, target, item);
                }
            }
            var duty = Comp<WGPilotDutyComponent>(pilot);
            // Repairs go on without it: a breach on the bridge is what keeps it off the shuttle console.
            if (!duty.AtHelm && item.Kind != WGCrewObjectiveKind.Repair)
            {
                state.Status = "awaiting-helm";
                continue;
            }
            state.Status = "running";
            // Docked or without thrust, a travel order waits on crew, a visitor or repairs, not on the flight.
            if (!travels || !duty.Docked && !EntityManager.System<WGCrewShipStatusSystem>().IsAdrift(grid))
                state.Elapsed += elapsed;
            if (item.Kind is WGCrewObjectiveKind.Repair or WGCrewObjectiveKind.Resupply or WGCrewObjectiveKind.Salvage or WGCrewObjectiveKind.Loot)
            {
                if (item.Kind != WGCrewObjectiveKind.Repair && !duty.OrdersCompleted)
                    continue;
                state.Status = _work.Advance(grid, group, item.Kind, target);
                if (state.Status != "complete")
                    continue;
                state.Items.RemoveAt(0);
                state.Started = false;
                state.Elapsed = 0;
                continue;
            }
            var completesOnArrival = item.Kind is WGCrewObjectiveKind.GoTo or WGCrewObjectiveKind.Dock or WGCrewObjectiveKind.Undock or WGCrewObjectiveKind.Retreat;
            // An attack is over once its target can neither move nor shoot.
            var targetDisabled = item.Kind == WGCrewObjectiveKind.Attack
                && EntityManager.System<WGCrewShipStatusSystem>().ShouldDisengage(grid, target, range: false);
            if (targetDisabled || (completesOnArrival ? duty.OrdersCompleted : item.Duration > 0 && state.Elapsed >= item.Duration))
            {
                _pilots.Hold(pilot);
                state.Items.RemoveAt(0);
                state.Started = false;
                state.Elapsed = 0;
                state.Status = state.Items.Count == 0 ? "complete" : "pending";
            }
            else if (travels && state.Elapsed >= state.Budget)
            {
                // Long overdue: the point can't be reached, so whoever runs the queue decides what comes next.
                Log.Debug($"{ToPrettyString(grid)} gave up a {item.Kind} after {state.Elapsed:0} s.");
                HoldCrew(grid, group);
                state.Paused = true;
                state.Status = "target-lost";
            }
        }
    }

    /// <summary>
    /// How long a travel order may run before its destination counts as unreachable: its duration when it has one,
    /// else twice the straight flight at cruise speed plus <see cref="TravelSlack"/>.
    /// </summary>
    private float TravelBudget(EntityUid pilot, EntityUid grid, EntityUid target, WGCrewObjective item)
    {
        if (item.Duration > 0)
            return item.Duration;

        var duty = Comp<WGPilotDutyComponent>(pilot);
        var from = _transform.GetWorldPosition(grid);
        var distance = item.Kind switch
        {
            WGCrewObjectiveKind.GoTo => (item.Position - from).Length(),
            WGCrewObjectiveKind.Retreat when TryComp<MapGridComponent>(target, out var targetGrid) =>
                (_transform.ToMapCoordinates(new EntityCoordinates(target, targetGrid.LocalAABB.Center)).Position - from).Length(),
            _ => duty.DockStandoff,
        };
        return TravelSlack + 2f * distance / MathF.Max(_pilots.TravelSpeed(duty, grid), 1f);
    }

    /// <summary>
    /// Once every pilot of the crew is down, or gave up the shuttle console hurt, another crewman aboard who is up takes over:
    /// officers who can fly first, gunners last, the least hurt among equals, and the old pilots stand down so two
    /// never share the shuttle console. Null when nobody can, and while a pilot is up but away or possessed. A shuttle console under another
    /// ship's fire doesn't stop it: the new pilot braves the fire as the old one did. Someone hurt past
    /// <see cref="WGCrewComponent.RelieveAt"/> takes it only when nobody fitter can, and a pilot stood down isn't put back until someone of its crew
    /// has reached the shuttle console, so crewmen who can't reach it don't hand it round.
    /// </summary>
    /// <summary>Where the grid's first anchored shuttle console stands.</summary>
    private EntityCoordinates? Console(EntityUid grid)
    {
        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid && xform.Anchored)
                return xform.Coordinates;
        }

        return null;
    }

    private EntityUid? Promote(EntityUid grid, string group)
    {
        // With every shuttle console destroyed there is nothing to take over: the pilot keeps its duty until one is rebuilt.
        if (!_pilots.HasHelm(grid))
        {
            NoteNoHeir(grid, "no helm");
            return null;
        }

        EntityUid? successor = null;
        EntityUid? standby = null;
        EntityUid? hurtest = null;
        var bestRank = float.MaxValue;
        var standbyRank = float.MaxValue;
        var hurtRank = float.MaxValue;
        var fallen = new List<EntityUid>();
        var relieved = false;
        var helmAt = Console(grid);
        var query = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crew, out var xform))
        {
            if (crew.Group != group)
                continue;
            if (crew.Duty == WGCrewDuties.Pilot)
            {
                if (_crew.HomeGrid(uid, crew) != grid)
                    continue;
                if (Able(uid))
                {
                    if (!GaveUpHelm(uid))
                        return null;
                    relieved = true;
                }
                fallen.Add(uid);
                continue;
            }
            // One shut where it can't walk to the shuttle console from, such as a dock behind blast doors, can't take it.
            if (xform.GridUid != grid || !Able(uid) || HasComp<ActorComponent>(uid)
                || !_planner.Reachable(grid, xform.Coordinates)
                || _crew.GetEngagement(uid) == MobEngagement.Never
                || !TryComp<HTNComponent>(uid, out var htn) || !htn.Enabled)
                continue;
            // Anyone hurt past RelieveAt takes the shuttle console only when nobody fitter can.
            if (_crewNumob.Relieved((uid, crew)))
            {
                if (_numob.Hurt(uid) < hurtRank)
                {
                    hurtRank = _numob.Hurt(uid);
                    hurtest = uid;
                }
                continue;
            }

            // Its hurt is under 1, so it only orders crewmen of one rank.
            // Among equals, the nearer of two to the shuttle console takes it, so it is manned at once.
            var hurt = _numob.Hurt(uid);
            var near = helmAt is { } at && xform.Coordinates.TryDistance(EntityManager, _transform, at, out var walk)
                ? MathF.Min(walk, 60f) / 120f
                : 0f;
            var rank = (crew.Duty == WGCrewDuties.Gunnery ? 4 : 0)
                       + (HasComp<WGPilotDutyComponent>(uid) ? 0 : 2)
                       + (_work.HasJob(uid) ? 1 : 0)
                       + hurt * 0.5f + near;
            // A pilot stood down waits until its crew has someone at the shuttle console again, unless nobody else can go.
            if (_stoodDown.ContainsKey(uid))
            {
                if (rank < standbyRank)
                {
                    standbyRank = rank;
                    standby = uid;
                }
                continue;
            }
            if (rank >= bestRank)
                continue;
            bestRank = rank;
            successor = uid;
        }
        successor ??= standby ?? hurtest;
        if (successor is not { } heir)
        {
            NoteNoHeir(grid, "nobody up to take it");
            return null;
        }

        _noHeirNoted.Remove(grid);
        _stoodDown.Remove(heir);
        _helmAway.Remove(heir);
        _helmSeen.Remove(heir);
        _relievedNoted.Remove(heir);
        var duty = EnsureComp<WGPilotDutyComponent>(heir);
        var navigation = Comp<WGCrewComponent>(heir).Navigation;
        foreach (var old in fallen)
        {
            if (TryComp<WGPilotDutyComponent>(old, out var oldDuty))
            {
                navigation = oldDuty.Navigation;
                duty.ReactToAttacks = oldDuty.ReactToAttacks;
                duty.FleeAttackers = oldDuty.FleeAttackers;
                duty.FaceThreats = oldDuty.FaceThreats;
                duty.AbsentCrewWait = oldDuty.AbsentCrewWait;
                duty.DockMaxAttempts = oldDuty.DockMaxAttempts;
            }
            if (Comp<WGCrewComponent>(old).Post is { } helm && helm.EntityId == grid)
                _crew.SetPost(heir, helm);
            _crew.SetDuty(old, WGCrewDuties.Guard);
            _helmAway.Remove(old);
            _helmSeen.Remove(old);
            _relievedNoted.Remove(old);
            _stoodDown[old] = group;
        }
        // A post left on another ship, such as a recalled boarder's, must not pull the new pilot off this one.
        if (Comp<WGCrewComponent>(heir).Post is not { } post || post.EntityId != grid)
            _crew.SetPost(heir, Transform(heir).Coordinates);
        _pilots.SetNavigation(heir, navigation);
        _work.CancelWorker(heir);
        _crew.SetDuty(heir, WGCrewDuties.Pilot);
        _captains.TakeOver(heir, grid, group, fallen);
        Log.Debug($"{ToPrettyString(heir)} takes over as pilot of {ToPrettyString(grid)}.");
        if (_numob.Tracing)
        {
            var found = _pilots.TryFindHelm(heir, out var console);
            var helm = found && _hazard.UnderFire(Transform(console).Coordinates);
            _numob.TraceNote(heir, "helm", $"takes over as pilot of {GetNetEntity(grid).Id}, hurt {_numob.Hurt(heir):0.00}, "
                + $"helm {(found ? GetNetEntity(console).Id.ToString() : "none found")}, helm under fire {helm}, "
                + $"old pilot relieved {relieved}");
        }
        return heir;
    }

    /// <summary>Whether a living crewman of this ship is off it, so the shuttle console may yet be manned when it is back.</summary>
    private bool CrewAway(EntityUid grid, string group)
    {
        var query = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crew, out var xform))
        {
            if (crew.Group == group && xform.GridUid != grid && !HasComp<ActorComponent>(uid) && _mobs.IsAlive(uid)
                && _crew.HomeGrid(uid, crew) == grid)
                return true;
        }

        return false;
    }

    private void Start(EntityUid pilot, EntityUid grid, EntityUid target, WGCrewObjective item)
    {
        var duty = Comp<WGPilotDutyComponent>(pilot);
        duty.ArrivalRange = item.Range;
        var targetCenter = new EntityCoordinates(target,
            TryComp<MapGridComponent>(target, out var targetGrid) ? targetGrid.LocalAABB.Center : Vector2.Zero);
        switch (item.Kind)
        {
            case WGCrewObjectiveKind.Hold: _pilots.Hold(pilot); break;
            case WGCrewObjectiveKind.Repair: _pilots.Hold(pilot); break;
            case WGCrewObjectiveKind.Resupply:
            case WGCrewObjectiveKind.Salvage: _pilots.Dock(pilot, target); break;
            case WGCrewObjectiveKind.Loot: _pilots.Dock(pilot, target); break;
            case WGCrewObjectiveKind.GoTo:
                _pilots.GoTo(pilot, new List<EntityCoordinates> { new(Transform(grid).MapUid!.Value, item.Position) }); break;
            case WGCrewObjectiveKind.Dock: _pilots.Dock(pilot, target); break;
            case WGCrewObjectiveKind.Undock: _pilots.Undock(pilot); break;
            case WGCrewObjectiveKind.Follow: _pilots.Follow(pilot, target, item.Range); break;
            case WGCrewObjectiveKind.Escort: _pilots.Escort(pilot, target, item.Range); break;
            case WGCrewObjectiveKind.Circle:
                _pilots.Loiter(pilot, targetCenter, item.Range, objective: WGCrewObjectiveKind.Circle); break;
            case WGCrewObjectiveKind.Loiter:
                _pilots.Loiter(pilot, targetCenter, item.Range); break;
            case WGCrewObjectiveKind.Attack:
                _pilots.Loiter(pilot, targetCenter, item.Range, objective: WGCrewObjectiveKind.Attack); break;
            case WGCrewObjectiveKind.Retreat:
                // Crew pilots keep clear of the destination's hull, so arrival allows for both hulls.
                duty.ArrivalRange = item.Range + _pilots.HullClearance(pilot, target);
                _pilots.GoTo(pilot, new List<EntityCoordinates> { targetCenter }); break;
        }
    }

    /// <summary>
    /// Reports all living and downed crews, including crews without queued objectives. The living make the rows; a
    /// downed crewman only counts toward a row of its living crewmates, so a dead boarder lying aboard another ship
    /// is no crew of it. A crew with nobody left alive is still listed where its men lie.
    /// </summary>
    public List<WGCrewSetupCrew> Snapshot()
    {
        var result = new Dictionary<(EntityUid Grid, string Group), WGCrewSetupCrew>();
        var living = new HashSet<(string Group, string Battlegroup)>();
        var members = new List<(EntityUid Uid, WGCrewComponent Crew, EntityUid Grid, bool Alive)>();
        // Paused crew count: a ship in stasis still has its crew and its orders.
        var query = AllEntityQuery<WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var member, out var memberCrew, out var transform))
        {
            if ((_work.HomeGrid(member) ?? transform.GridUid) is not { } home)
                continue;
            var alive = _mobs.IsAlive(member);
            if (alive)
                living.Add((memberCrew.Group, memberCrew.Battlegroup));
            members.Add((member, memberCrew, home, alive));
        }

        // The living first, so their rows exist before the downed are counted.
        foreach (var (uid, crew, grid, alive) in members.Where(entry => entry.Alive).Concat(members.Where(entry => !entry.Alive)))
        {
            var key = (grid, crew.Group);
            if (!result.TryGetValue(key, out var row))
            {
                if (!alive && crew.Battlegroup.Length > 0 && living.Contains((crew.Group, crew.Battlegroup)))
                    continue;
                row = new WGCrewSetupCrew { Grid = GetNetEntity(grid), Group = crew.Group, Status = Loc.GetString("wg-crew-objective-status-manual") };
                row.Settings.Navigation = crew.Navigation.Clone();
                if (_queues.TryGetValue(key, out var state))
                {
                    row.Objectives = state.Items.ToList();
                    row.Status = Loc.GetString($"wg-crew-objective-status-{state.Status}");
                }
                result.Add(key, row);
            }
            row.Members++;
            row.Settings.Group = crew.Group;
            row.Settings.Battlegroup = crew.Battlegroup;
            row.Settings.Disengage = crew.Disengage;
            row.Settings.Skill = crew.Skill;
            row.Settings.DisengageRange = crew.DisengageRange;
            // Reported so a settings round trip through Crew Setup does not put a raider's troubles on the air.
            if (!crew.CallsForHelp)
                row.Settings.CallsForHelp = false;
            if (TryComp<WGPilotDutyComponent>(uid, out var pilot))
            {
                row.Settings.Navigation = pilot.Navigation.Clone();
                row.Settings.FaceThreats = pilot.FaceThreats;
                if (_mobs.IsAlive(uid))
                    SetActivity(row, pilot);
            }
            if (TryComp<CompanyComponent>(uid, out var company))
                row.Settings.Company = company.CompanyName.Id;
            if (TryComp<NpcFactionMemberComponent>(uid, out var faction))
                row.Settings.Faction = faction.Factions.FirstOrDefault().Id ?? "WGCrew";
            if (TryComp<WGCrewSecurityComponent>(uid, out var security))
            {
                row.Settings.BoardingResponse = security.Boarding;
                row.Settings.DockingResponse = security.Docking;
            }
            if (TryComp<WGCaptainComponent>(uid, out var captain))
                row.Settings.HeaveTo = captain.HeaveTo;
            if (TryComp<WGRadioOperatorComponent>(uid, out var radio))
            {
                row.Settings.Callsign = radio.Callsign ?? string.Empty;
                row.Settings.LocalChannel = radio.LocalChannel.Id;
                row.Settings.AlertChannel = radio.AlertChannel.Id;
                if (!radio.CallsForHelp)
                    row.Settings.CallsForHelp = false;
            }
            if (alive)
                row.Alive++;
        }
        AddVirtualRows(result);
        foreach (var (key, row) in result)
        {
            if (!_queues.TryGetValue(key, out var state) || state.Items.Count == 0)
                continue;
            if (state.Status != "running")
            {
                row.Activity = row.Status;
                continue;
            }
            row.Activity = Loc.GetString($"wg-crew-activity-{state.Items[0].Kind.ToString().ToLowerInvariant()}");
            row.ActivityTarget = state.Items[0].Target ?? row.ActivityTarget;
        }
        return result.Values.ToList();
    }

    /// <summary>What the pilot is flying right now, for crews without a running queue.</summary>
    private void SetActivity(WGCrewSetupCrew row, WGPilotDutyComponent pilot)
    {
        var escort = pilot.Orders == WGPilotOrder.Follow && pilot.EscortOffset != null;
        row.Activity = Loc.GetString($"wg-crew-activity-{(escort ? "escort" : pilot.Orders.ToString().ToLowerInvariant())}");
        EntityUid? target = pilot.Orders switch
        {
            WGPilotOrder.Follow => pilot.FollowTarget,
            WGPilotOrder.Dock => pilot.DockTarget,
            WGPilotOrder.Loiter => pilot.LoiterCenter?.EntityId,
            _ => null,
        };
        row.ActivityTarget = target is { } uid && !TerminatingOrDeleted(uid) ? GetNetEntity(uid) : null;
    }

    private sealed class QueueState
    {
        public readonly List<WGCrewObjective> Items = new();
        public bool Started;
        public bool Paused;
        /// <summary>The captain suspended the pilot's course since the last tick that ran the task.</summary>
        public bool Evaded;
        public float Elapsed;
        /// <summary>Seconds the current travel order may run before it counts as unreachable.</summary>
        public float Budget;
        public EntityUid? Pilot;
        public string Status = "pending";
    }
}
