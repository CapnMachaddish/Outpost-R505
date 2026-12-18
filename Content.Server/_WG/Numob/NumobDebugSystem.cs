using Content.Server._WG.Numob.HTN;
using System.Linq;
using System.Text;
using Content.Server.Administration.Managers;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared._WG.Numob;
using Content.Shared.Administration;
using Content.Shared.NPC;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Builds the one text readout of a mob's AI state, and sends subscribed admins the readout of each mob near them. The
/// <c>numob</c> command prints the same readout, and with <c>why</c> records how the plans of one mob are chosen and end.
/// </summary>
public sealed partial class NumobDebugSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobWorkBoardSystem _board = default!;
    [Dependency] private MobCommsSystem _comms = default!;
    [Dependency] private MobHiveSystem _hive = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobAimSystem _aim = default!;
    [Dependency] private MobInventorySystem _inventory = default!;
    [Dependency] private MobMemorySystem _memory = default!;
    [Dependency] private MobMoraleSystem _moraleSystem = default!;
    [Dependency] private Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobCombatSystem _combat = default!;
    [Dependency] private MobSquadSystem _squadSystem = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobEvaSystem _eva = default!;
    [Dependency] private MobHazardSystem _hazard = default!;

    private const float Range = 20f;
    private const int Lines = 5;
    private const int TraitsPerLine = 4;
    private const int WatchRecords = 8;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan ReportShown = TimeSpan.FromSeconds(3);

    private readonly HashSet<ICommonSession> _subscribers = new();

    /// <summary>The mob each subscriber has its cursor on.</summary>
    private readonly Dictionary<ICommonSession, NetEntity?> _detail = new();
    private readonly List<ICommonSession> _dropped = new();
    private readonly HashSet<Entity<NumobComponent>> _mobs = new();
    private readonly StringBuilder _text = new();
    private readonly List<string> _path = new();
    private readonly StringBuilder _why = new();
    private readonly StringBuilder _record = new();
    private readonly Dictionary<EntityUid, PlanWatch> _watched = new();
    private readonly List<EntityUid> _unwatch = new();
    private readonly List<(string Compound, int Branch)> _running = new();
    private readonly List<(string Compound, int Branch, int Parent)> _nodes = new();
    private readonly Queue<(HTNTask Task, int Parent)> _queue = new();
    private TimeSpan _next;

    /// <summary>A mob whose plans are recorded, the plan last seen and what was recorded, newest last.</summary>
    private sealed class PlanWatch
    {
        public HTNPlan? Plan;
        public Dictionary<(string Compound, int Branch), string>? Rejected;
        public readonly List<string> Records = new();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RequestNumobDebugMessage>(OnRequest);
    }

    private void OnRequest(RequestNumobDebugMessage msg, EntitySessionEventArgs args)
    {
        if (msg.Enabled && _admin.HasAdminFlag(args.SenderSession, AdminFlags.Debug))
        {
            _subscribers.Add(args.SenderSession);
            _detail[args.SenderSession] = msg.Detail;
        }
        else
        {
            _subscribers.Remove(args.SenderSession);
            _detail.Remove(args.SenderSession);
        }
    }

    public override void Update(float frameTime)
    {
        if (_watched.Count > 0)
            WatchPlans();

        if (_subscribers.Count == 0 || _timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;

        foreach (var session in _subscribers)
        {
            if (session.Status == SessionStatus.Disconnected)
            {
                _dropped.Add(session);
                continue;
            }

            var message = new NumobDebugMessage();

            if (!_admin.HasAdminFlag(session, AdminFlags.Debug))
            {
                _dropped.Add(session);
                RaiseNetworkEvent(message, session.Channel);
                continue;
            }

            if (session.AttachedEntity is { } attached)
            {
                _mobs.Clear();
                _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(attached), Range, _mobs);

                var wanted = _detail.GetValueOrDefault(session);
                foreach (var mob in _mobs)
                {
                    // A dead mob has lost its traits and decides nothing.
                    if (_mobState.IsDead(mob))
                        continue;

                    var net = GetNetEntity(mob);
                    var (brief, detail) = Describe(mob, net == wanted);
                    message.Text[net] = brief;
                    if (net == wanted)
                        message.Detail[net] = detail;
                }
            }

            RaiseNetworkEvent(message, session.Channel);
        }

        foreach (var session in _dropped)
        {
            _subscribers.Remove(session);
            _detail.Remove(session);
        }

        _dropped.Clear();
    }

    /// <summary>Builds the readout for one mob, with its last <paramref name="logLines"/> decisions.</summary>
    public string Describe(Entity<NumobComponent> mob, int logLines = Lines)
    {
        var (brief, rest) = Describe(mob, true, logLines);
        return rest.Length > 0 ? brief + "\n" + rest : brief;
    }

    /// <summary>
    /// Builds the readout for one mob: a short part with its family, state, task and target, and the rest.
    /// </summary>
    private (string Short, string Detail) Describe(Entity<NumobComponent> mob, bool detail, int logLines = Lines)
    {
        var ai = mob.Comp;
        _text.Clear();
        _text.Append(ai.ActiveFamily?.Id ?? "-");

        var state = false;

        if (!HasComp<ActiveNPCComponent>(mob))
            AppendState(ref state, Loc.GetString("numob-debug-asleep"));

        if (TryComp<MobWaryComponent>(mob, out var wary))
            AppendState(ref state, Loc.GetString("numob-debug-wary", ("state", wary.State.ToString())));

        if (TryComp<MobMoraleComponent>(mob, out var morale))
        {
            AppendState(ref state,
                Loc.GetString("numob-debug-morale",
                    ("state", morale.State.ToString()),
                    ("morale", morale.Morale.ToString("F2")),
                    ("suppression", _moraleSystem.GetSuppression(mob).ToString("F2"))));

            if (morale.LastStand)
                AppendState(ref state, Loc.GetString("numob-debug-last-stand"));
        }

        if (TryComp<MobDormantComponent>(mob, out var dormant))
        {
            AppendState(ref state,
                Loc.GetString(dormant.Returning ? "numob-debug-returning"
                    : dormant.Awake ? "numob-debug-awake"
                    : "numob-debug-dormant"));
        }

        var now = _timing.CurTime;
        AppendPlan(mob);
        if (TryComp<MobCommandComponent>(mob, out var command) && command.Kind != MobCommandKind.None)
        {
            AppendLine(Loc.GetString("numob-debug-command", ("kind", command.Kind.ToString()),
                ("issuer", command.Issuer ?? "-"), ("priority", command.Priority)));
            foreach (var held in command.Suspended)
            {
                AppendLine(Loc.GetString("numob-debug-held-order", ("kind", held.Kind.ToString()),
                    ("issuer", held.Issuer ?? "-")));
            }

            if (command.Unreachable != TimeSpan.Zero)
                AppendLine(Loc.GetString("numob-debug-no-path"));
        }

        AppendJob(mob);
        if (TryComp<HTNComponent>(mob, out var tree) && tree.PlanningJob is { } planning)
            AppendLine(Loc.GetString("numob-debug-planning", ("status", planning.Status.ToString()),
                ("failures", planning.WgPathFailures?.Count ?? 0)));

        if (TryComp<MobPatternComponent>(mob, out var pattern) && pattern.Target != null)
            AppendLine(Loc.GetString("numob-debug-pattern", ("phase", pattern.Phase + 1), ("step", pattern.Step + 1),
                ("windup", Math.Max(0, ((pattern.ExecuteAt ?? now) - now).TotalSeconds).ToString("F1")),
                ("recovery", Math.Max(0, (pattern.Ready - now).TotalSeconds).ToString("F1"))));

        if (_board.OnBreak(mob))
            AppendLine(Loc.GetString("numob-debug-break"));
        else if (CompOrNull<MobWorkerComponent>(mob)?.Post is { } post && Exists(post))
            AppendLine(Loc.GetString("numob-debug-post", ("post", Name(post))));

        TryComp<MobSensesComponent>(mob, out var senses);
        if (senses?.Hostile is { } hostile && Exists(hostile))
        {
            var seen = senses.HostileVisible ? "numob-debug-target-seen" : "numob-debug-target-hidden";
            AppendLine(Loc.GetString(seen,
                ("name", Name(hostile)),
                ("distance", senses.HostileDistance.ToString("F1"))));
        }

        var brief = _text.ToString();
        if (!detail)
            return (brief, string.Empty);

        _text.Clear();
        for (var i = 0; i < ai.ActiveTraits.Count; i++)
        {
            _text.Append(i == 0 ? string.Empty : i % TraitsPerLine == 0 ? "\n" : "+").Append(ai.ActiveTraits[i].Id);
        }

        if (senses != null)
        {
            if (TryComp<MobHiveComponent>(mob, out var body) && _hive.TryGetHive(mob, out var hive))
            {
                var task = body.Withdrawing ? "numob-debug-hive-withdrawing"
                    : body.SentAt != null ? "numob-debug-hive-sent"
                    : now < body.ScoutUntil ? "numob-debug-hive-scout"
                    : senses.Hostile != null ? "numob-debug-hive-fighting"
                    : "numob-debug-hive-held";
                AppendLine(Loc.GetString("numob-debug-hive",
                    ("id", hive.Id),
                    ("bodies", hive.Members.Count),
                    ("committed", hive.Committed),
                    ("known", hive.Known.Count),
                    ("mode", hive.Mode.ToString()),
                    ("task", Loc.GetString(task))));
            }

            if (TryComp<MobCommsComponent>(mob, out var comms))
            {
                if (comms.Pending != null || now - comms.LastReport < ReportShown
                    && comms.LastReport > TimeSpan.Zero)
                    AppendLine(Loc.GetString("numob-debug-comms-report"));
                else if (_comms.IsResponding(comms, senses, now))
                    AppendLine(Loc.GetString("numob-debug-comms-responding"));
                else if (now < senses.BracedUntil)
                    AppendLine(Loc.GetString("numob-debug-comms-braced"));
            }

            if (now < senses.AlertUntil)
            {
                AppendLine(Loc.GetString("numob-debug-alert",
                    ("kind", senses.AlertKind.ToString()),
                    ("seconds", (senses.AlertUntil - now).TotalSeconds.ToString("F0"))));
            }

            if (now < senses.TenseUntil)
                AppendLine(Loc.GetString("numob-debug-tense",
                    ("seconds", (senses.TenseUntil - now).TotalSeconds.ToString("F0"))));

            if (TryComp<MobMemoryComponent>(mob, out var memory)
                && _memory.GetPhase((mob, memory)) is var phase and not MobAlertPhase.Calm)
            {
                AppendLine(Loc.GetString("numob-debug-phase",
                    ("phase", phase.ToString()),
                    ("seconds", (memory.PhaseUntil - now).TotalSeconds.ToString("F0"))));
            }

            if (senses.Awareness.Count > 0)
            {
                AppendLine(Loc.GetString("numob-debug-noticing",
                    ("awareness", senses.Awareness.Values.Max().ToString("F2"))));
            }
        }

        if (_gun.TryGetGun(mob, out var gun))
        {
            var count = new GetAmmoCountEvent();
            RaiseLocalEvent(gun.Owner, ref count);
            AppendLine(Loc.GetString("numob-debug-gun",
                ("name", Name(gun.Owner)),
                ("count", count.Count),
                ("capacity", count.Capacity),
                ("class", _combat.GetGunClass(gun.Owner).ToString())));

            if (TryComp<MobInventoryComponent>(mob, out var carried) && carried.MostReserve > 0)
            {
                _text.Append(' ').Append(Loc.GetString("numob-debug-ammo",
                    ("reserve", carried.Reserve),
                    ("most", carried.MostReserve),
                    ("state", carried.AmmoState.ToString())));
            }

            if (_inventory.IsDry(mob, false))
                _text.Append(' ').Append(Loc.GetString("numob-debug-dry"));

            if (_aim.IsBlocked(mob))
                _text.Append(' ').Append(Loc.GetString("numob-debug-blocked"));
        }

        AppendBody(mob, now);

        if (TryComp<MobCoverComponent>(mob, out var cover))
        {
            if (now < cover.DuckUntil)
            {
                AppendLine(Loc.GetString("numob-debug-ducking",
                    ("seconds", (cover.DuckUntil - now).TotalSeconds.ToString("F1"))));
            }
            else if (now < cover.NoCoverUntil)
                AppendLine(Loc.GetString("numob-debug-no-cover"));
        }

        if (_squadSystem.TryGetGroup(mob, out var group) && TryComp<MobSquadComponent>(mob, out var member))
        {
            AppendLine(Loc.GetString("numob-debug-squad",
                ("id", group.Id),
                ("count", group.Members.Count),
                ("role", member.Role.ToString()),
                ("confidence", group.Confidence.ToString("F2"))));

            if (group.Retreating)
                _text.Append(' ').Append(Loc.GetString("numob-debug-retreating"));

            if (group.Surrendered)
                _text.Append(' ').Append(Loc.GetString("numob-debug-surrendered"));
            else if (group.Routing)
                _text.Append(' ').Append(Loc.GetString("numob-debug-routing"));
        }

        if (TryComp<MobSquadComponent>(mob, out var squad) && squad.SlotTarget != null && now < squad.SlotUntil)
        {
            AppendLine(Loc.GetString("numob-debug-slot",
                ("seconds", (squad.SlotUntil - now).TotalSeconds.ToString("F1"))));
        }

        if (_squadSystem.GetOrder(mob) is var order and not MobSquadOrderKind.None)
            AppendLine(Loc.GetString("numob-debug-order", ("kind", order.ToString())));

        if (TryComp<MobMercyComponent>(mob, out var mercy) && (mercy.Foe != null || mercy.Taken.Count > 0))
        {
            AppendLine(Loc.GetString("numob-debug-mercy",
                ("name", mercy.Foe is { } foe && Exists(foe) ? Name(foe) : "-"),
                ("taken", mercy.Taken.Count)));
        }

        if (TryComp<MobAreaComponent>(mob, out var area))
        {
            AppendLine(Loc.GetString("numob-debug-area",
                ("left", area.Box.Left.ToString("F0")),
                ("bottom", area.Box.Bottom.ToString("F0")),
                ("right", area.Box.Right.ToString("F0")),
                ("top", area.Box.Top.ToString("F0"))));
        }

        for (var i = 1; i <= Math.Min(logLines, ai.Log.Length); i++)
        {
            var decision = ai.Log[(ai.LogNext - i + ai.Log.Length) % ai.Log.Length];
            if (decision.Kind == null)
                break;

            var age = (_timing.CurTime - decision.At).TotalSeconds;
            _text.Append('\n').Append($"{decision.Kind,-15}{decision.Score,6:F2}{age,7:F1}s");
        }

        return (brief, _text.ToString());
    }

    /// <summary>
    /// Appends the path of compound tasks the mob's running task sits under, down to its operator, or its root task
    /// while it has no plan.
    /// </summary>
    private void AppendPlan(EntityUid mob)
    {
        if (!TryComp<HTNComponent>(mob, out var htn))
            return;

        if (htn.Plan is not { } plan || plan.Index >= plan.Tasks.Count)
        {
            AppendLine(Loc.GetString("numob-debug-doing", ("task", NumobSystem.ShortTask(_ai.PlanRoot(htn).Task))));
            return;
        }

        // The root is the family's own; the path starts below it.
        _path.Clear();
        if (RunningPath(htn, plan))
        {
            for (var i = 1; i < _running.Count; i++)
            {
                _path.Add(NumobSystem.ShortTask(_running[i].Compound));
            }
        }

        _path.Add(NumobSystem.ShortOperator(plan.CurrentOperator));
        AppendLine(Loc.GetString("numob-debug-doing", ("task", string.Join(" > ", _path))));
    }

    /// <summary>
    /// Fills <see cref="_running"/> with the compounds from the root down to the plan's running task and the branch
    /// taken in each, by replaying the planner's decomposition from the plan's branch record. False when the replay
    /// doesn't match the plan, as after the trees were reloaded.
    /// </summary>
    private bool RunningPath(HTNComponent htn, HTNPlan plan)
    {
        _running.Clear();
        _nodes.Clear();
        _queue.Clear();
        _queue.Enqueue((_ai.PlanRoot(htn), -1));
        var record = 0;
        var primitive = 0;
        var running = -1;

        while (_queue.TryDequeue(out var entry))
        {
            if (entry.Task is HTNCompoundTask compound)
            {
                if (record >= plan.BranchTraversalRecord.Count
                    || !_proto.TryIndex<HTNCompoundPrototype>(compound.Task, out var proto)
                    || plan.BranchTraversalRecord[record] >= proto.Branches.Count)
                    return false;

                var branch = plan.BranchTraversalRecord[record++];
                _nodes.Add((compound.Task, branch, entry.Parent));
                foreach (var task in proto.Branches[branch].Tasks)
                {
                    _queue.Enqueue((task, _nodes.Count - 1));
                }
            }
            else if (entry.Task is HTNPrimitiveTask)
            {
                if (primitive >= plan.Tasks.Count || !ReferenceEquals(entry.Task, plan.Tasks[primitive]))
                    return false;

                if (primitive == plan.Index)
                    running = entry.Parent;

                primitive++;
            }
        }

        if (primitive != plan.Tasks.Count || running < 0)
            return false;

        for (var node = running; node >= 0; node = _nodes[node].Parent)
        {
            _running.Add((_nodes[node].Compound, _nodes[node].Branch));
        }

        _running.Reverse();
        return true;
    }

    /// <summary>
    /// Appends the job the running plan works for, read from its steps' effects, else the mob's highest job under way
    /// marked as not in the plan.
    /// </summary>
    private void AppendJob(EntityUid mob)
    {
        string? name = null;
        string? planned = null;
        if (TryComp<HTNComponent>(mob, out var htn) && htn.Plan is { } plan)
        {
            // MobPickJobGoalOperator and MobJobStepOperator put the job and its step in their effects.
            foreach (var effects in plan.Effects)
            {
                if (effects == null)
                    continue;

                if (effects.TryGetValue(NumobBlackboard.JobStep, out var jobName)
                    || effects.TryGetValue(NumobBlackboard.JobGoal, out jobName))
                    name ??= jobName as string;
                if (effects.TryGetValue(NumobBlackboard.JobStage, out var jobStage)
                    || effects.TryGetValue(NumobBlackboard.JobGoalStage, out jobStage))
                    planned ??= jobStage as string;
            }
        }

        var active = _jobs.TryGetActiveJob(mob, out var top, out var topStage);
        if (name != null && _jobs.TryGet(name, out var job))
        {
            var stage = job.Stage(mob);
            AppendLine(Loc.GetString("numob-debug-job", ("job", name), ("stage", planned ?? stage), ("priority", job.Priority)));
            if (planned != null && planned != stage)
                _text.Append(' ').Append(Loc.GetString("numob-debug-job-moved", ("stage", stage)));

            if (active && !ReferenceEquals(top, job))
                AppendLine(Loc.GetString("numob-debug-job-other", ("job", top.JobName), ("stage", topStage)));
        }
        else if (active)
        {
            AppendLine(Loc.GetString("numob-debug-job-waiting", ("job", top.JobName), ("stage", topStage), ("priority", top.Priority)));
        }
    }

    /// <summary>Appends the engagement rule, air, hazard, overwatch and drawn weapon state, where they differ from idle.</summary>
    private void AppendBody(EntityUid mob, TimeSpan now)
    {
        if (TryComp<MobRulesComponent>(mob, out var rules) && rules.Engagement != MobEngagement.OnSight)
            AppendLine(Loc.GetString("numob-debug-rules", ("engagement", rules.Engagement.ToString())));

        if (TryComp<MobEvaComponent>(mob, out var eva))
        {
            if (_eva.IsImmune(mob))
                AppendLine(Loc.GetString("numob-debug-eva-immune"));
            else if (now < eva.PreparedUntil)
                AppendLine(Loc.GetString("numob-debug-eva-internals"));

            if (!_eva.IsImmune(mob) && _eva.LowTank((mob, eva)))
                AppendLine(Loc.GetString("numob-debug-eva-low"));
        }

        if (TryComp<MobHazardComponent>(mob, out var hazard))
        {
            if (now < hazard.HurtUntil)
            {
                AppendLine(Loc.GetString("numob-debug-hazard-hurt",
                    ("seconds", (hazard.HurtUntil - now).TotalSeconds.ToString("F1"))));
            }
            else if (_hazard.InHazard((mob, hazard)))
                AppendLine(Loc.GetString("numob-debug-hazard-on"));

            if (now < hazard.AreaHurtUntil)
            {
                AppendLine(Loc.GetString("numob-debug-hazard-area",
                    ("seconds", (hazard.AreaHurtUntil - now).TotalSeconds.ToString("F0"))));
            }
        }

        if (TryComp<MobOverwatchComponent>(mob, out var overwatch) && overwatch.Target is { } covered
            && Exists(covered) && now < overwatch.Until)
        {
            AppendLine(Loc.GetString("numob-debug-overwatch",
                ("name", Name(covered)),
                ("seconds", (now - overwatch.Since).TotalSeconds.ToString("F0"))));
        }

        if (TryComp<MobInventoryComponent>(mob, out var inventory))
        {
            if (inventory.Drawn is { } drawn && Exists(drawn))
            {
                AppendLine(Loc.GetString("numob-debug-drawn",
                    ("name", Name(drawn)),
                    ("slot", inventory.HolsterSlot ?? Loc.GetString("numob-debug-drawn-hand"))));
            }

            if (now < inventory.ReloadAt)
            {
                AppendLine(Loc.GetString("numob-debug-reloading",
                    ("seconds", (inventory.ReloadAt - now).TotalSeconds.ToString("F1"))));
            }
            else if (inventory.EmptySince > TimeSpan.Zero)
            {
                AppendLine(Loc.GetString("numob-debug-empty",
                    ("seconds", (now - inventory.EmptySince).TotalSeconds.ToString("F1"))));
            }
        }
    }

    /// <summary>Whether the mob's plans are being recorded.</summary>
    public bool IsWatched(EntityUid mob)
    {
        return _watched.ContainsKey(mob);
    }

    /// <summary>Starts or stops recording how the mob's plans are chosen and end. Off for every mob by default.</summary>
    public void Watch(EntityUid mob, bool watch)
    {
        if (!TryComp<HTNComponent>(mob, out var htn))
            return;

        if (!watch)
        {
            _watched.Remove(mob);
            htn.Blackboard.Remove<bool>(NumobBlackboard.Watch);
        }
        else if (!_watched.ContainsKey(mob))
        {
            htn.Blackboard.SetValue(NumobBlackboard.Watch, true);
            _watched[mob] = new PlanWatch { Plan = htn.Plan };
        }
    }

    /// <summary>Attach the accepted planner's observations to the watched actor.</summary>
    internal void Planned(EntityUid mob, Dictionary<(string Compound, int Branch), string> rejected)
    {
        if (_watched.TryGetValue(mob, out var watch))
            watch.Rejected = rejected;
    }

    /// <summary>Record why a plan was interrupted, including the new owner of a displaced claim.</summary>
    internal void Interrupted(EntityUid mob, string reason, EntityUid? claimant)
    {
        if (_watched.TryGetValue(mob, out var watch))
            Record(watch, Loc.GetString(reason, ("owner", claimant?.ToString() ?? string.Empty)));
    }

    /// <summary>
    /// Explains the mob's choice: on the path to its running task, each branch tried before the one taken and the first
    /// condition that held it back during planning; then what was recorded while watched.
    /// </summary>
    public string Explain(EntityUid mob)
    {
        _why.Clear();
        if (!TryComp<HTNComponent>(mob, out var htn))
            return _why.ToString();

        _why.Append(Loc.GetString("numob-debug-why-header"));
        AppendRejected(_why, htn);
        if (_watched.TryGetValue(mob, out var watch) && watch.Records.Count > 0)
        {
            _why.Append('\n').Append(Loc.GetString("numob-debug-why-recorded"));
            foreach (var record in watch.Records)
            {
                _why.Append('\n').Append(record);
            }
        }

        return _why.ToString();
    }

    /// <summary>Records each watched mob's plan as it changes: how the last one ended, and what the new one passed over.</summary>
    private void WatchPlans()
    {
        foreach (var (uid, watch) in _watched)
        {
            if (!TryComp<HTNComponent>(uid, out var htn))
            {
                _unwatch.Add(uid);
                continue;
            }

            if (htn.Plan == watch.Plan)
                continue;

            var time = _timing.CurTime.TotalSeconds.ToString("F1");
            if (watch.Plan is { Tasks.Count: > 0 } ended)
            {
                // A plan ran past its last task, gave way to a better one in the same update, or was dropped: a step
                // failed or something cut it off without a plan to replace it.
                var reason = ended.Index >= ended.Tasks.Count ? "numob-debug-why-finished"
                    : htn.Plan != null ? "numob-debug-why-replaced"
                    : "numob-debug-why-dropped";
                var at = NumobSystem.ShortOperator(ended.Tasks[Math.Min(ended.Index, ended.Tasks.Count - 1)].Operator);
                Record(watch, Loc.GetString(reason, ("time", time), ("task", at)));
            }

            watch.Plan = htn.Plan;
            if (htn.Plan == null)
                continue;

            _record.Clear();
            _record.Append(Loc.GetString("numob-debug-why-new", ("time", time)));
            AppendRejected(_record, htn);
            Record(watch, _record.ToString());
        }

        foreach (var uid in _unwatch)
        {
            _watched.Remove(uid);
        }

        _unwatch.Clear();
    }

    private static void Record(PlanWatch watch, string text)
    {
        watch.Records.Add(text);
        if (watch.Records.Count > WatchRecords)
            watch.Records.RemoveAt(0);
    }

    /// <summary>
    /// Appends, for each compound on the path to the running task, the branches before the one taken and why each was
    /// passed over; with no plan, every branch of the root.
    /// </summary>
    private void AppendRejected(StringBuilder text, HTNComponent htn)
    {
        if (htn.Plan is not { } plan || plan.Index >= plan.Tasks.Count || !RunningPath(htn, plan))
        {
            // No plan: every branch the last attempt turned down, at any depth.
            if (_watched.TryGetValue(htn.Blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), out var watch)
                && watch.Rejected is { } rejected)
            {
                foreach (var (key, node) in rejected)
                {
                    text.Append('\n').Append(Loc.GetString("numob-debug-why-unmet",
                        ("compound", NumobSystem.ShortTask(key.Compound)), ("branch", key.Branch + 1), ("condition", node)));
                }
            }
            return;
        }

        foreach (var (compound, branch) in _running)
        {
            AppendBranches(text, htn.Blackboard, compound, branch);
        }
    }

    /// <summary>Appends why each branch of the compound before <paramref name="chosen"/> was passed over.</summary>
    private void AppendBranches(StringBuilder text, NPCBlackboard blackboard, string compound, int chosen)
    {
        if (_watched.TryGetValue(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), out var watch)
            && watch.Rejected is { } rejected)
        {
            foreach (var (key, node) in rejected)
            {
                if (key.Compound == compound && key.Branch < chosen)
                    text.Append('\n').Append(Loc.GetString("numob-debug-why-unmet",
                        ("compound", NumobSystem.ShortTask(compound)), ("branch", key.Branch + 1), ("condition", node)));
            }
        }

        text.Append('\n').Append(Loc.GetString("numob-debug-why-took", ("compound", NumobSystem.ShortTask(compound)), ("branch", chosen + 1)));
    }

    private void AppendLine(string text)
    {
        _text.Append('\n').Append(text);
    }

    private void AppendState(ref bool any, string text)
    {
        _text.Append(any ? "  " : "\n").Append(text);
        any = true;
    }
}
