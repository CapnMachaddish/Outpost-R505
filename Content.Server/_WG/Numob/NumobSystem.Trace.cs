using System.Globalization;
using System.Text;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared._WG.CCVar;
using Content.Shared.Damage;
using Content.Shared.NPC;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

public sealed partial class NumobSystem
{
    private const string TraceNone = "-";

    private readonly Dictionary<EntityUid, TraceSeen> _traceSeen = new();
    private readonly List<EntityUid> _traceGone = new();
    private ISawmill _traceLog = default!;
    private bool _trace;

    private void InitializeTrace()
    {
        _traceLog = LogManager.GetSawmill("numob.trace");
        Subs.CVar(_cfg, NumobCVars.NumobTrace, OnTraceChanged, true);
    }

    private void OnTraceChanged(bool value)
    {
        _trace = value;
        _traceSeen.Clear();
    }

    /// <summary>Writes one trace line: time, net id, prototype, family, kind and detail.</summary>
    private void Trace(Entity<NumobComponent> mob, string kind, string text)
    {
        var meta = MetaData(mob);
        var time = _timing.CurTime.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture);
        var proto = meta.EntityPrototype?.ID ?? TraceNone;
        var family = mob.Comp.ActiveFamily?.Id ?? TraceNone;
        _traceLog.Info($"{time} {meta.NetEntity.Id} {proto} {family} {kind} {text}");
    }

    /// <summary>Whether trace lines are being written.</summary>
    public bool Tracing => _trace;

    /// <summary>Writes a trace line of the given kind for a mob, when tracing is on.</summary>
    public void TraceNote(EntityUid uid, string kind, string text)
    {
        if (_trace && TryComp<NumobComponent>(uid, out var ai))
            Trace((uid, ai), kind, text);
    }

    /// <summary>Writes a trace line about any entity, such as a player's footstep, when tracing is on.</summary>
    public void TraceEntity(EntityUid uid, string kind, string text)
    {
        if (!_trace)
            return;

        var time = _timing.CurTime.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture);
        var proto = MetaData(uid).EntityPrototype?.ID ?? TraceNone;
        _traceLog.Info($"{time} {GetNetEntity(uid).Id} {proto} {TraceNone} {kind} {text}");
    }

    /// <summary>Writes the damage a mob took by type, who dealt it, and whether that was an ally.</summary>
    public void TraceHurt(EntityUid uid, EntityUid? origin, DamageSpecifier damage, bool ally)
    {
        if (!_trace || !TryComp<NumobComponent>(uid, out var ai))
            return;

        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        foreach (var (type, amount) in damage.DamageDict)
        {
            if (amount <= 0)
                continue;

            if (text.Length > 0)
                text.Append('+');

            text.Append(amount.Float().ToString("F1", culture)).Append(type);
        }

        var by = origin is { } dealer && Exists(dealer)
            ? $"{GetNetEntity(dealer).Id} {MetaData(dealer).EntityPrototype?.ID ?? TraceNone}"
            : TraceNone;
        Trace((uid, ai), "hurt", $"{text} by {by}{(ally ? " ally" : string.Empty)}");
    }

    /// <summary>Writes a decision as it is recorded.</summary>
    private void TraceDecision(Entity<NumobComponent> mob, MobDecisionKind kind, MapCoordinates? position, float score)
    {
        var culture = CultureInfo.InvariantCulture;
        var at = position is { } pos
            ? $"{pos.Position.X.ToString("F1", culture)},{pos.Position.Y.ToString("F1", culture)}"
            : TraceNone;
        Trace(mob, "decision", $"{kind} {at} {score.ToString("F2", culture)}");
    }

    /// <summary>Writes a line for each traced mob whose plan, senses or state differ from the last look.</summary>
    private void PollTrace(TimeSpan now)
    {
        var polled = 0;
        var query = EntityQueryEnumerator<NumobComponent>();
        while (query.MoveNext(out var uid, out var ai))
        {
            PollTrace((uid, ai), now);
            polled++;
        }

        if (_traceSeen.Count <= polled)
            return;

        foreach (var uid in _traceSeen.Keys)
        {
            if (!HasComp<NumobComponent>(uid))
                _traceGone.Add(uid);
        }

        foreach (var uid in _traceGone)
        {
            _traceSeen.Remove(uid);
        }

        _traceGone.Clear();
    }

    /// <summary>Traces a plan as the planner accepts it, so one that ends before the next look still shows.</summary>
    public void TracePlanAccepted(EntityUid uid)
    {
        if (!_trace || !TryComp<NumobComponent>(uid, out var ai))
            return;

        if (!_traceSeen.TryGetValue(uid, out var seen))
            _traceSeen[uid] = seen = new TraceSeen();

        PollPlan((uid, ai), seen);
    }

    private void PollTrace(Entity<NumobComponent> mob, TimeSpan now)
    {
        if (!_traceSeen.TryGetValue(mob, out var seen))
            _traceSeen[mob] = seen = new TraceSeen();

        TryComp<MobSensesComponent>(mob, out var senses);
        PollPlan(mob, seen);
        PollSenses(mob, seen, senses, now);
        PollState(mob, seen, senses, now);
    }

    /// <summary>
    /// Compares the mob's plan and the step it is on with the last look. A line names the root branch, the steps
    /// passed since the last look and, when a plan goes away, how it ended and the step it was on.
    /// </summary>
    private void PollPlan(Entity<NumobComponent> mob, TraceSeen seen)
    {
        TryComp<HTNComponent>(mob, out var htn);
        var plan = htn?.Plan;
        // A failed melee step takes its component with it, so its status is kept from the looks before.
        if (TryComp<NPCMeleeCombatComponent>(mob, out var melee))
            seen.Melee = melee.Status;

        if (plan == seen.Plan)
        {
            if (plan == null || plan.Index == seen.Index)
                return;

            Trace(mob, "plan",
                $"{seen.Label} step {plan.Index + 1}/{plan.Tasks.Count} {Steps(plan, seen.Index + 1, plan.Index)}");
            seen.Index = plan.Index;
            return;
        }

        if (seen.Plan is { } old)
        {
            // The plan may have moved on between the last look and its end.
            var at = Math.Clamp(Math.Max(seen.Index, old.Index), 0, old.Tasks.Count - 1);
            var failed = htn != null && htn.Blackboard.TryGetValue<HTNPlan>(NumobBlackboard.FailedPlan, out var lost, EntityManager)
                         && lost == old;
            var how = failed ? "failed" : plan != null ? "replaced" : at == old.Tasks.Count - 1 ? "ended" : "stopped early";
            var meleeNote = failed && seen.Melee is { } status ? $" melee {status}" : string.Empty;
            Trace(mob, "plan", $"{seen.Label} {how} at step {at + 1}/{old.Tasks.Count} {Step(old.Tasks[at])}{meleeNote}");
        }

        seen.Plan = plan;
        seen.Melee = null;
        if (plan == null || htn == null)
        {
            seen.Index = -1;
            seen.Label = TraceNone;
            return;
        }

        seen.Label = BranchLabel(htn, plan);
        seen.Index = plan.Index;
        Trace(mob, "plan", $"{seen.Label} start step {plan.Index + 1}/{plan.Tasks.Count} {Steps(plan, 0, plan.Index)}");
    }

    /// <summary>The root branch a plan came from: its index and its first task.</summary>
    private string BranchLabel(HTNComponent htn, HTNPlan plan)
    {
        if (plan.BranchTraversalRecord.Count == 0)
            return $"[{TraceNone}]";

        var branch = plan.BranchTraversalRecord[0];
        if (!_proto.TryIndex<HTNCompoundPrototype>(PlanRoot(htn).Task, out var root)
            || branch < 0
            || branch >= root.Branches.Count
            || root.Branches[branch].Tasks is not { Count: > 0 } tasks)
            return $"[{branch}]";

        var first = tasks[0] switch
        {
            HTNCompoundTask compound => ShortTask(compound.Task),
            HTNPrimitiveTask primitive => Step(primitive),
            _ => TraceNone,
        };

        return $"[{branch} {first}]";
    }

    /// <summary>
    /// The steps of a plan from one index to another, so steps that began and ended in one tick show too.
    /// </summary>
    private static string Steps(HTNPlan plan, int from, int to)
    {
        var text = string.Empty;
        for (var i = Math.Max(from, 0); i <= to && i < plan.Tasks.Count; i++)
        {
            text = text.Length == 0 ? Step(plan.Tasks[i]) : $"{text}>{Step(plan.Tasks[i])}";
        }

        return text;
    }

    private static string Step(HTNPrimitiveTask task)
    {
        return ShortOperator(task.Operator);
    }

    /// <summary>A compound task's ID without the numob prefix and the Compound word, for traces and the debug panel.</summary>
    public static string ShortTask(string compound)
    {
        return compound.Replace("WGNumob", string.Empty).Replace("Compound", string.Empty);
    }

    /// <summary>An operator's type name without the Operator word, for traces and the debug panel.</summary>
    public static string ShortOperator(HTNOperator op)
    {
        return op.GetType().Name.Replace("Operator", string.Empty);
    }

    /// <summary>Compares the mob's target, whether it sees it, and its alert with the last look.</summary>
    private void PollSenses(Entity<NumobComponent> mob, TraceSeen seen, MobSensesComponent? senses, TimeSpan now)
    {
        EntityUid? hostile = null;
        var visible = false;
        MobAlertKind? alert = null;

        if (senses != null)
        {
            if (senses.Hostile is { } target && Exists(target))
            {
                hostile = target;
                visible = senses.HostileVisible;
            }

            if (now < senses.AlertUntil)
                alert = senses.AlertKind;
        }

        if (hostile != seen.Hostile || visible != seen.Visible)
        {
            seen.Hostile = hostile;
            seen.Visible = visible;

            if (hostile is { } found)
            {
                var meta = MetaData(found);
                var proto = meta.EntityPrototype?.ID ?? TraceNone;
                Trace(mob, "senses", $"target {meta.NetEntity.Id} {proto} {(visible ? "seen" : "hidden")}");
            }
            else
            {
                Trace(mob, "senses", $"target {TraceNone}");
            }
        }

        if (alert != seen.Alert)
        {
            seen.Alert = alert;
            Trace(mob, "senses", $"alert {alert?.ToString() ?? TraceNone}");
        }
    }

    /// <summary>Compares whether the mob is asleep, dormant, tense or fleeing with the last look.</summary>
    private void PollState(Entity<NumobComponent> mob, TraceSeen seen, MobSensesComponent? senses, TimeSpan now)
    {
        var state = TraceState.None;

        if (!HasComp<ActiveNPCComponent>(mob))
            state |= TraceState.Asleep;

        if (TryComp<MobDormantComponent>(mob, out var dormant) && !dormant.Awake && !dormant.Returning)
            state |= TraceState.Dormant;

        if (senses != null && now < senses.TenseUntil)
            state |= TraceState.Tense;

        if (TryComp<MobMoraleComponent>(mob, out var morale) && morale.State == MobMoraleState.Flee
            || TryComp<MobWaryComponent>(mob, out var wary) && wary.State == MobWaryState.Flee)
        {
            state |= TraceState.Fleeing;
        }

        if (state == seen.State)
            return;

        seen.State = state;
        var text = state == TraceState.None
            ? TraceNone
            : state.ToString().ToLowerInvariant().Replace(", ", ",");
        Trace(mob, "state", text);
    }

    /// <summary>What the trace last saw of one mob.</summary>
    private sealed class TraceSeen
    {
        public HTNPlan? Plan;
        public int Index = -1;
        public string Label = TraceNone;
        public EntityUid? Hostile;
        public bool Visible;
        public MobAlertKind? Alert;
        public TraceState State;

        /// <summary>The NPC melee status last seen during the plan, shown when the plan fails.</summary>
        public CombatStatus? Melee;
    }

    /// <summary>The states a state line lists.</summary>
    [Flags]
    private enum TraceState : byte
    {
        None = 0,
        Asleep = 1 << 0,
        Dormant = 1 << 1,
        Tense = 1 << 2,
        Fleeing = 1 << 3,
    }
}
