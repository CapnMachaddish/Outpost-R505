using Content.Server._WG.Numob.HTN.Preconditions;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.Preconditions;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.Systems;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>A speculative failed route. Only an accepted planning attempt may start the order timeout.</summary>
internal readonly record struct MobCommandFailure(MobCommandKind Kind, EntityCoordinates Destination);

/// <summary>
/// Lets outside systems, such as encounter directors, command mobs: move, retreat, hold, follow, attack or stand down.
/// Any HTN mob whose root task carries the command branches (<c>MobCommandPrecondition</c>) takes them, numob or not;
/// this system keeps the command, ends it when it is done or runs out, and raises <see cref="MobCommandEndedEvent"/>
/// on the mob.
/// </summary>
public sealed partial class MobCommandSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The <see cref="MobAggroSystem"/> owner of the aggro an attack command gives the mob on its target.</summary>
    public const string CommandAggro = "numob-command";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>How long a move, retreat or hold may have no path to its point before it fails.</summary>
    public static readonly TimeSpan UnreachableTime = TimeSpan.FromSeconds(3);

    /// <summary>How long a move, retreat or hold may go without coming closer to its point before it fails.</summary>
    public static readonly TimeSpan StallTime = TimeSpan.FromSeconds(15);

    private const string CommandWalk = "MobCommand";
    private TimeSpan _nextCheck;

    /// <summary>Mobs whose command changed, which drop their plan on the next update.</summary>
    private readonly HashSet<EntityUid> _restart = new();
    private readonly List<EntityUid> _restarting = new();
    private readonly List<EntityUid> _clearing = new();

    /// <summary>Whether each root task reads commands, by root task ID.</summary>
    private readonly Dictionary<string, bool> _commandRoots = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<Content.Shared.GameTicking.RoundRestartCleanupEvent>(_ =>
        {
            _nextCheck = TimeSpan.Zero;
            _restart.Clear();
            _restarting.Clear();
            _clearing.Clear();
        });

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<MobCommandComponent, NPCStayAwakeEvent>(OnStayAwake);
        SubscribeLocalEvent<MobCommandComponent, MindAddedMessage>(OnMindAdded);
    }

    /// <summary>A player who takes the mob takes it out of every command, held ones too.</summary>
    private void OnMindAdded(Entity<MobCommandComponent> ent, ref MindAddedMessage args)
    {
        Clear(ent);
    }

    private void OnStayAwake(Entity<MobCommandComponent> ent, ref NPCStayAwakeEvent args)
    {
        args.StaysAwake |= NeedsMovement(ent);
    }

    /// <summary>Stationary guards can sleep until displaced or given a new order.</summary>
    private bool NeedsMovement(Entity<MobCommandComponent> ent)
    {
        return ent.Comp.Kind is MobCommandKind.Move or MobCommandKind.Retreat or MobCommandKind.Follow or MobCommandKind.Attack
            || ent.Comp.Kind == MobCommandKind.Hold && !AtGoal(ent);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<HTNCompoundPrototype>())
            _commandRoots.Clear();
    }

    /// <summary>Whether the mob takes commands: it is alive, nobody plays it and its HTN root task reads them.</summary>
    public bool CanCommand(EntityUid mob)
    {
        return TryComp<HTNComponent>(mob, out var htn) && TakesCommands(htn.RootTask.Task) && _mobState.IsAlive(mob)
            && !HasComp<ActorComponent>(mob) && CompOrNull<MindContainerComponent>(mob)?.HasMind != true;
    }

    /// <summary>
    /// Whether the root task, through its subtrees, has a branch for a kind of command: a
    /// <see cref="MobCommandPrecondition"/> that names kinds, as the shared command subtrees do. Cached per root.
    /// </summary>
    public bool TakesCommands(string root)
    {
        if (_commandRoots.TryGetValue(root, out var takes))
            return takes;

        takes = ReadsCommands(root, new HashSet<string>());
        _commandRoots[root] = takes;
        return takes;
    }

    private bool ReadsCommands(string compound, HashSet<string> seen)
    {
        if (!seen.Add(compound) || !_proto.TryIndex<HTNCompoundPrototype>(compound, out var prototype))
            return false;

        foreach (var branch in prototype.Branches)
        {
            if (NamesKinds(branch.Preconditions))
                return true;

            foreach (var task in branch.Tasks)
            {
                if (task is HTNCompoundTask sub && ReadsCommands(sub.Task, seen)
                    || task is HTNPrimitiveTask primitive && NamesKinds(primitive.Preconditions))
                    return true;
            }
        }

        return false;
    }

    private static bool NamesKinds(List<HTNPrecondition> preconditions)
    {
        foreach (var precondition in preconditions)
        {
            if (precondition is MobCommandPrecondition { Kinds.Count: > 0 })
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gives the mob a command in place of any it had. False when the mob takes no commands, or when another issuer's
    /// running command has a higher <see cref="MobCommand.Priority"/>.
    /// </summary>
    public bool Command(EntityUid mob, MobCommand command)
    {
        if (!CanCommand(mob) || command.Kind == MobCommandKind.None
            || !Valid(command.Kind, command.Point, command.Target))
            return false;

        var now = _timing.CurTime;
        if (TryComp<MobCommandComponent>(mob, out var current) && current.Kind != MobCommandKind.None
            && current.Issuer != command.Issuer && command.Priority < current.Priority
            && (current.Until == TimeSpan.Zero || now < current.Until))
            return false;

        var comp = current ?? EnsureComp<MobCommandComponent>(mob);
        var until = command.Duration > TimeSpan.Zero ? now + command.Duration : TimeSpan.Zero;

        // The same command again only renews it, so a director that repeats itself doesn't restart the plan.
        if (comp.Issuer == command.Issuer && comp.Kind == command.Kind && comp.Point == command.Point && comp.Target == command.Target
            && comp.Range.Equals(command.Range) && comp.Fight == command.Fight)
        {
            comp.Until = until;
            comp.Priority = command.Priority;
            return true;
        }

        if (comp.Kind != MobCommandKind.None)
        {
            // Another issuer's higher command, such as a surrender over a patrol, holds the running one to resume later.
            if (comp.Issuer != command.Issuer && command.Priority > comp.Priority)
                Suspend((mob, comp));
            else
                End((mob, comp), MobCommandEnd.Replaced, false, false);
        }

        Start((mob, comp), command.Kind, command.Point, command.Target, command.Range, command.Fight, until,
            command.Issuer, command.Priority);
        return true;
    }

    /// <summary>Puts a command on the mob as the running one, claiming what it needs, and drops its plan.</summary>
    private void Start(Entity<MobCommandComponent> ent, MobCommandKind kind, EntityCoordinates point, EntityUid? target,
        float range, bool fight, TimeSpan until, string? issuer, int priority)
    {
        var comp = ent.Comp;
        comp.Kind = kind;
        comp.Point = point;
        comp.Target = target;
        comp.Range = range;
        comp.Fight = fight;
        comp.Until = until;
        comp.Issuer = issuer;
        comp.Priority = priority;
        comp.Unreachable = TimeSpan.Zero;
        _jobs.ClearProgress(ent, CommandWalk);

        if (kind == MobCommandKind.Attack)
            Mark(ent);
        else if (kind == MobCommandKind.StandDown)
            _aggro.ReleaseAll(ent, MobSensesSystem.AlertAggro);

        if (NeedsMovement(ent) && CompOrNull<MindContainerComponent>(ent)?.HasMind != true
            && TryComp<HTNComponent>(ent, out var htn) && htn.Enabled && !_npc.IsAwake(ent, htn))
            _npc.WakeNPC(ent, htn);

        Replan(ent);
    }

    /// <summary>Holds the running command on the stack, releasing an attack's claim until it resumes.</summary>
    private void Suspend(Entity<MobCommandComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Kind == MobCommandKind.Attack && comp.Target is { } target)
            _aggro.Release(ent, target, CommandAggro);

        comp.Suspended.Add(new MobSuspendedCommand(comp.Kind, comp.Point, comp.Target, comp.Range, comp.Fight,
            comp.Until, comp.Issuer, comp.Priority));
        comp.Kind = MobCommandKind.None;
    }

    /// <summary>Resumes the latest held command that is still valid; those that are not end as failed or expired.</summary>
    private void Resume(Entity<MobCommandComponent> ent)
    {
        var now = _timing.CurTime;
        var list = ent.Comp.Suspended;
        while (list.Count > 0)
        {
            var held = list[^1];
            list.RemoveAt(list.Count - 1);
            MobCommandEnd? failed = null;
            if (held.Until != TimeSpan.Zero && now >= held.Until)
                failed = MobCommandEnd.Expired;
            else if (!Valid(held.Kind, held.Point, held.Target))
                failed = MobCommandEnd.Failed;

            if (failed is { } reason)
            {
                RaiseEnded(ent, held, reason);
                continue;
            }

            Start(ent, held.Kind, held.Point, held.Target, held.Range, held.Fight, held.Until, held.Issuer, held.Priority);
            return;
        }
    }

    private bool Valid(MobCommandKind kind, EntityCoordinates point, EntityUid? target)
    {
        if (UsesPoint(kind))
            return point.IsValid(EntityManager);
        if (UsesTarget(kind))
            return target is { } t && !TerminatingOrDeleted(t);

        return kind == MobCommandKind.StandDown;
    }

    /// <summary>Whether the kind sends the mob to a point: move, retreat or hold.</summary>
    private static bool UsesPoint(MobCommandKind kind)
    {
        return kind is MobCommandKind.Move or MobCommandKind.Retreat or MobCommandKind.Hold;
    }

    /// <summary>Whether the kind is about a target: follow or attack.</summary>
    private static bool UsesTarget(MobCommandKind kind)
    {
        return kind is MobCommandKind.Follow or MobCommandKind.Attack;
    }

    /// <summary>Raises the end of a held command.</summary>
    private void RaiseEnded(EntityUid mob, MobSuspendedCommand held, MobCommandEnd reason)
    {
        var ev = new MobCommandEndedEvent(held.Kind, held.Issuer, reason);
        RaiseLocalEvent(mob, ref ev);
    }

    /// <summary>Drops held commands, those of <paramref name="issuer"/> only when one is named, raising their end.</summary>
    private void DropSuspended(Entity<MobCommandComponent> ent, string? issuer, MobCommandEnd reason)
    {
        var list = ent.Comp.Suspended;
        for (var i = list.Count - 1; i >= 0; i--)
        {
            var held = list[i];
            if (issuer != null && held.Issuer != issuer)
                continue;

            list.RemoveAt(i);
            RaiseEnded(ent, held, reason);
        }
    }

    /// <summary>
    /// Clears the mob's command, only if <paramref name="issuer"/> gave it when one is named, along with that issuer's
    /// held commands. A held command of another issuer then resumes. With no issuer, every command goes.
    /// </summary>
    public void Clear(EntityUid mob, string? issuer = null)
    {
        if (!TryComp<MobCommandComponent>(mob, out var comp))
            return;

        Entity<MobCommandComponent> ent = (mob, comp);
        DropSuspended(ent, issuer, MobCommandEnd.Cleared);
        if (comp.Kind != MobCommandKind.None && (issuer == null || comp.Issuer == issuer))
            End(ent, MobCommandEnd.Cleared);
    }

    /// <summary>Clears every mob's command that <paramref name="issuer"/> gave.</summary>
    public void ClearByIssuer(string issuer)
    {
        _clearing.Clear();
        var query = EntityQueryEnumerator<MobCommandComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Kind != MobCommandKind.None && comp.Issuer == issuer || HoldsFrom(comp, issuer))
                _clearing.Add(uid);
        }

        foreach (var uid in _clearing)
        {
            Clear(uid, issuer);
        }

        _clearing.Clear();
    }

    private static bool HoldsFrom(MobCommandComponent comp, string issuer)
    {
        foreach (var held in comp.Suspended)
        {
            if (held.Issuer == issuer)
                return true;
        }

        return false;
    }

    /// <summary>The mob's running command, if it has one.</summary>
    public bool TryGetCommand(EntityUid mob, out MobCommandKind kind, out string? issuer)
    {
        kind = MobCommandKind.None;
        issuer = null;
        if (!TryComp<MobCommandComponent>(mob, out var comp) || comp.Kind == MobCommandKind.None)
            return false;

        kind = comp.Kind;
        issuer = comp.Issuer;
        return true;
    }

    /// <summary>The kind of command the mob follows now, None without one.</summary>
    public MobCommandKind Kind(EntityUid mob)
    {
        return CompOrNull<MobCommandComponent>(mob)?.Kind ?? MobCommandKind.None;
    }

    /// <summary>The mob an attack command sends it after, or null.</summary>
    public EntityUid? AttackTarget(EntityUid mob)
    {
        return CompOrNull<MobCommandComponent>(mob) is { Kind: MobCommandKind.Attack } comp ? comp.Target : null;
    }

    /// <summary>Whether the mob may fight while it carries out its command.</summary>
    public bool MayFight(EntityUid mob)
    {
        return CompOrNull<MobCommandComponent>(mob) is not { Kind: not MobCommandKind.None } comp || comp.Fight;
    }

    /// <summary>Where the command sends the mob and how close counts as there. False with nowhere to go.</summary>
    public bool TryGetGoal(EntityUid mob, out EntityCoordinates goal, out float range)
    {
        goal = EntityCoordinates.Invalid;
        range = 0f;
        if (!TryComp<MobCommandComponent>(mob, out var comp))
            return false;

        range = comp.Range;
        switch (comp.Kind)
        {
            case MobCommandKind.Move:
            case MobCommandKind.Retreat:
            case MobCommandKind.Hold:
                goal = comp.Point;
                break;
            case MobCommandKind.Follow:
            case MobCommandKind.Attack:
                if (comp.Target is not { } target || TerminatingOrDeleted(target))
                    return false;
                goal = new EntityCoordinates(target, default);
                break;
            default:
                return false;
        }

        return goal.IsValid(EntityManager);
    }

    /// <summary>Whether the mob stands within range of where its command sends it.</summary>
    public bool AtGoal(EntityUid mob)
    {
        if (!TryGetGoal(mob, out var goal, out var range))
            return false;

        var own = _transform.GetMapCoordinates(mob);
        var there = _transform.ToMapCoordinates(goal);
        return own.MapId == there.MapId && (own.Position - there.Position).Length() <= range;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Copied out first: a plan's shutdown may give a mob a new command.
        _restarting.AddRange(_restart);
        _restart.Clear();
        foreach (var mob in _restarting)
        {
            _jobs.DropPlan(mob, "numob-debug-interrupt-command");
        }

        _restarting.Clear();

        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckInterval;
        var query = EntityQueryEnumerator<MobCommandComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Suspended.Count > 0)
                PruneSuspended((uid, comp), now);

            if (comp.Kind == MobCommandKind.None)
                continue;

            if (!CanCommand(uid))
            {
                DropSuspended((uid, comp), null, MobCommandEnd.Failed);
                End((uid, comp), MobCommandEnd.Failed);
            }
            else if (comp.Until != TimeSpan.Zero && now >= comp.Until)
                End((uid, comp), MobCommandEnd.Expired);
            else
                Check((uid, comp));
        }
    }

    /// <summary>Ends held commands whose time ran out while they waited.</summary>
    private void PruneSuspended(Entity<MobCommandComponent> ent, TimeSpan now)
    {
        var list = ent.Comp.Suspended;
        for (var i = list.Count - 1; i >= 0; i--)
        {
            var held = list[i];
            if (held.Until == TimeSpan.Zero || now < held.Until)
                continue;

            list.RemoveAt(i);
            RaiseEnded(ent, held, MobCommandEnd.Expired);
        }
    }

    /// <summary>
    /// Ends a move or retreat once there, a point the mob has long had no path to or has stopped getting closer to,
    /// an attack once the target is down and a follow once it is gone.
    /// </summary>
    private void Check(Entity<MobCommandComponent> ent)
    {
        // A point whose grid went away can never be reached, and no path test would ever say so.
        if (UsesPoint(ent.Comp.Kind) && !ent.Comp.Point.IsValid(EntityManager))
        {
            End(ent, MobCommandEnd.Failed);
            return;
        }

        var atGoal = UsesPoint(ent.Comp.Kind) && AtGoal(ent);
        var unreachable = ent.Comp.Unreachable != TimeSpan.Zero && _timing.CurTime - ent.Comp.Unreachable >= UnreachableTime
            || Stalled(ent, atGoal);
        switch (ent.Comp.Kind)
        {
            case MobCommandKind.Move:
            case MobCommandKind.Retreat:
                if (atGoal)
                {
                    MoveHome(ent);
                    End(ent, MobCommandEnd.Done);
                }
                else if (unreachable)
                    End(ent, MobCommandEnd.Failed);
                break;
            case MobCommandKind.Hold:
                // Held there, the point is home, so a hard leash doesn't blind the mob to hostiles around it.
                if (atGoal)
                    MoveHome(ent);
                else if (unreachable)
                    End(ent, MobCommandEnd.Failed);
                break;
            case MobCommandKind.Follow:
                // A drone, cart or vehicle may be followed too: only a mob's death ends it.
                if (ent.Comp.Target is not { } followed || TerminatingOrDeleted(followed)
                    || HasComp<MobStateComponent>(followed) && !_mobState.IsAlive(followed))
                    End(ent, MobCommandEnd.Failed);
                break;
            case MobCommandKind.Attack:
                if (ent.Comp.Target is not { } target || TerminatingOrDeleted(target) || !_senses.IsFighting(target))
                    End(ent, MobCommandEnd.Done);
                else
                    Mark(ent);
                break;
        }
    }

    /// <summary>Discard a stale route result if a different order has taken over.</summary>
    internal void CommitFailure(EntityUid mob, MobCommandFailure failed)
    {
        if (Kind(mob) == failed.Kind && TryGetGoal(mob, out var current, out _) && current.Equals(failed.Destination))
            SetReachable(mob, false);
    }

    /// <summary>
    /// Notes whether the point of a move, retreat or hold has a path from the mob, from its command move's planning.
    /// One without a path for <see cref="UnreachableTime"/> fails the command.
    /// </summary>
    public void SetReachable(EntityUid mob, bool reachable)
    {
        if (!TryComp<MobCommandComponent>(mob, out var comp)
            || !UsesPoint(comp.Kind))
            return;

        if (reachable)
            comp.Unreachable = TimeSpan.Zero;
        else if (comp.Unreachable == TimeSpan.Zero)
            comp.Unreachable = _timing.CurTime;
    }

    /// <summary>Holding position or engaging a hostile suspends the progress timeout.</summary>
    private bool Stalled(Entity<MobCommandComponent> ent, bool atGoal)
    {
        if (!UsesPoint(ent.Comp.Kind))
            return false;

        var occupied = atGoal || ent.Comp.Fight && _senses.Sense(ent) is { Hostile: not null };
        return _jobs.Stalled(ent, CommandWalk, ent.Comp.Point, StallTime, occupied);
    }

    /// <summary>Makes the point a mob was sent to its new leash home, so it stays there instead of walking back.</summary>
    private void MoveHome(Entity<MobCommandComponent> ent)
    {
        if (!TryComp<MobLeashComponent>(ent, out var leash) || !ent.Comp.Point.IsValid(EntityManager)
            || leash.Home == ent.Comp.Point)
            return;

        leash.Home = ent.Comp.Point;
        leash.HomeGrid = _transform.GetGrid(ent.Comp.Point);
        // The group key reads the leash's home grid; re-key now rather than at the next poll.
        _groups.Refresh(ent);
    }

    /// <summary>Makes the attack target known to the mob and hostile to it, even for a mob that would rather flee.</summary>
    private void Mark(Entity<MobCommandComponent> ent)
    {
        if (ent.Comp.Target is not { } target)
            return;

        _aggro.Claim(ent, target, CommandAggro);
        if (TryComp<MobSensesComponent>(ent, out var senses))
            _senses.MarkHostile((ent, senses), _transform.GetMapCoordinates(target), null, target, _timing.CurTime);
    }

    /// <summary>
    /// Ends the running command and raises its end. Unless another command takes its place
    /// (<paramref name="resume"/> off), the latest held command resumes.
    /// </summary>
    private void End(Entity<MobCommandComponent> ent, MobCommandEnd reason, bool replan = true, bool resume = true)
    {
        var kind = ent.Comp.Kind;
        var issuer = ent.Comp.Issuer;
        if (kind == MobCommandKind.Attack && ent.Comp.Target is { } target)
        {
            // A target that hit the mob keeps the aggro as long as the hit is remembered, as any attacker would.
            if (TryComp<MobSensesComponent>(ent, out var senses) && senses.Threat == target
                && _timing.CurTime < senses.ThreatUntil)
                _aggro.Claim(ent, target, MobSensesSystem.AlertAggro, senses.ThreatUntil);

            _aggro.Release(ent, target, CommandAggro);
        }

        _jobs.ClearProgress(ent, CommandWalk);
        ent.Comp.Kind = MobCommandKind.None;
        ent.Comp.Target = null;
        ent.Comp.Point = EntityCoordinates.Invalid;
        ent.Comp.Issuer = null;
        ent.Comp.Priority = MobCommand.Director;
        ent.Comp.Until = TimeSpan.Zero;
        ent.Comp.Unreachable = TimeSpan.Zero;

        var ev = new MobCommandEndedEvent(kind, issuer, reason);
        RaiseLocalEvent(ent, ref ev);

        // The handler may have given a new command already.
        if (resume && ent.Comp.Kind == MobCommandKind.None && ent.Comp.Suspended.Count > 0)
        {
            Resume(ent);
            if (ent.Comp.Kind != MobCommandKind.None)
                return;
        }

        if (replan)
            Replan(ent);
    }

    /// <summary>
    /// Has the mob drop its plan on the next update, so its next plan follows the new command. A plain replan isn't
    /// enough: HTN keeps the old plan over a new one through the same branches, such as one move for another. It
    /// waits for the update since a command may come from inside the mob's own plan, as through a hit it lands.
    /// </summary>
    private void Replan(EntityUid mob)
    {
        _restart.Add(mob);
    }
}
