using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server._WG.Remade.Conversion;
using Content.Server._WG.Remade.Holds;
using Content.Server._WG.Remade.Structures;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks.Operators;
using Content.Server.NPC.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.Stunnable;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Remade.Pack;

/// <summary>
/// The Remade's own additions to numob's hunting. Numob hides a lone one from its prey, calls the others and rings the
/// prey before they rush (the <c>WGRemadeStalker</c> doctrine); this springs one that is holding back when the prey
/// turns away, sends a watched one running for the others (the blackboard key the lure branch walks to), and brings
/// everything near in when someone is pinned.
/// </summary>
public sealed partial class WGRemadeStalkSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobLurkSystem _lurk = default!;
    [Dependency] private MobPackSystem _pack = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobSquadSystem _squad = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGRemadeHoldSystem _holds = default!;
    [Dependency] private WGRemadeVoiceSystem _voice = default!;

    /// <summary>Blackboard key holding who a luring Remade runs to. The lure branch walks there.</summary>
    public const string LureKey = "WGRemadeLure";

    private static readonly TimeSpan CheckRate = TimeSpan.FromSeconds(0.5);

    /// <summary>It has reached the others once it is this close to the one it ran for.</summary>
    private const float LureArrive = 4f;

    private readonly HashSet<Entity<WGRemadeFeederComponent>> _near = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRemadePinnedEvent>(OnPinned);

        // Reads what numob's lurk and pack passes just decided.
        UpdatesAfter.Add(typeof(MobLurkSystem));
        UpdatesAfter.Add(typeof(MobPackSystem));
    }

    /// <summary>
    /// Whether numob has it hiding from its prey, circling it or waiting its turn at it, so it shouldn't cry out,
    /// charge or grab.
    /// </summary>
    public bool HoldsBack(EntityUid uid)
    {
        return _lurk.ShouldLurk(uid) || _pack.ShouldShadow(uid) || WaitsItsTurn(uid);
    }

    /// <summary>Whether enough of its own are at its prey already, so numob gives it no place there yet.</summary>
    public bool WaitsItsTurn(EntityUid uid)
    {
        return TryComp<MobSquadComponent>(uid, out var squad)
            && squad.Melee
            && _senses.Sense(uid) is { Allies: > 0, Hostile: { } prey }
            && !_senses.IsRushed(uid)
            && !_squad.CanHold((uid, squad), prey);
    }

    /// <summary>
    /// It has just picked out prey: numob decides now, not at its next pass, whether it hides or circles, so it doesn't
    /// cry out or charge in the gap.
    /// </summary>
    public void Sighted(EntityUid uid)
    {
        if (!HasComp<NumobComponent>(uid))
            return;

        _lurk.Reassess(uid);
        _pack.Reassess(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGRemadeStalkComponent, ActiveNPCComponent, MobSensesComponent>();
        while (query.MoveNext(out var uid, out var stalk, out _, out var senses))
        {
            if (now < stalk.NextCheck)
                continue;

            stalk.NextCheck = now + CheckRate;
            Check((uid, stalk), senses, now);
        }
    }

    private void Check(Entity<WGRemadeStalkComponent> ent, MobSensesComponent senses, TimeSpan now)
    {
        var stalk = ent.Comp;
        var lurking = _lurk.ShouldLurk(ent);
        if (!lurking && !_pack.ShouldShadow(ent) || _mobState.IsDead(ent))
        {
            stalk.UnwatchedSince = null;
            stalk.WatchedSince = null;
            EndLure(ent);
            return;
        }

        // A new prey starts both clocks afresh: the old one's back being turned says nothing about this one.
        if (senses.Hostile != stalk.Prey)
        {
            stalk.Prey = senses.Hostile;
            stalk.UnwatchedSince = null;
            stalk.WatchedSince = null;
        }

        if (senses.Hostile is not { } prey || !senses.HostileVisible || TerminatingOrDeleted(prey))
        {
            stalk.UnwatchedSince = null;
            stalk.WatchedSince = null;
            RunLure(ent, now);
            return;
        }

        // Its prey can't fight back just now: floored, stunned, in a maw, or with another Remade already on it.
        if (Helpless(prey))
        {
            stalk.UnwatchedSince = null;
            stalk.WatchedSince = null;
            stalk.Springs++;
            EndLure(ent);
            Spring(ent);
            Howl(ent);
            return;
        }

        var offset = _transform.GetWorldPosition(ent) - _transform.GetWorldPosition(prey);
        if (Watching(_transform.GetWorldRotation(prey).ToWorldVec(), offset, stalk.WatchAngle))
        {
            stalk.UnwatchedSince = null;
            stalk.WatchedSince ??= now;
            if (lurking && stalk.LureUntil == null && (now - stalk.WatchedSince.Value).TotalSeconds >= stalk.LureAfter)
                TryLure(ent, now);

            RunLure(ent, now);
            return;
        }

        // Its back is turned.
        stalk.WatchedSince = null;
        stalk.UnwatchedSince ??= now;
        if (offset.Length() > stalk.BackTurnedRange || (now - stalk.UnwatchedSince.Value).TotalSeconds < stalk.BackTurnedAfter)
        {
            RunLure(ent, now);
            return;
        }

        stalk.UnwatchedSince = null;
        stalk.Springs++;
        EndLure(ent);
        Spring(ent);
        Howl(ent);
    }

    /// <summary>Whether someone facing along a direction has a thing at an offset from them in front, within a half angle.</summary>
    public static bool Watching(Vector2 facing, Vector2 offset, float halfAngleDegrees)
    {
        if (offset.LengthSquared() < 0.0001f)
            return true;

        if (facing.LengthSquared() < 0.0001f)
            return false;

        var cos = Vector2.Dot(Vector2.Normalize(facing), Vector2.Normalize(offset));
        return cos >= MathF.Cos(halfAngleDegrees * MathF.PI / 180f);
    }

    /// <summary>Whether someone is in no state to defend themselves, which is when the ones holding back go in.</summary>
    public bool Helpless(EntityUid prey)
    {
        return _holds.IsHeld(prey)
            || HasComp<KnockedDownComponent>(prey)
            || HasComp<StunnedComponent>(prey)
            || HasComp<WGMawHeldComponent>(prey);
    }

    private void Spring(EntityUid uid)
    {
        _lurk.Spring(uid);
        _pack.Spring(uid);
    }

    /// <summary>It is already going in with an attack: numob doesn't send it off to hide or circle halfway through.</summary>
    public void GoneIn(EntityUid uid)
    {
        Spring(uid);
    }

    /// <summary>Watched, with others some way off: it cries out and runs for the nearest of them.</summary>
    private void TryLure(Entity<WGRemadeStalkComponent> ent, TimeSpan now)
    {
        var stalk = ent.Comp;
        if (now < stalk.NextLure)
            return;

        var here = _transform.GetMapCoordinates(ent);
        _near.Clear();
        _lookup.GetEntitiesInRange(here, stalk.LureReach, _near);
        EntityUid? best = null;
        var bestGap = float.MaxValue;
        foreach (var other in _near)
        {
            if (other.Owner == ent.Owner || _mobState.IsDead(other) || !HasComp<ActiveNPCComponent>(other))
                continue;

            var gap = Vector2.Distance(_transform.GetMapCoordinates(other).Position, here.Position);
            if (gap < stalk.LureGap || gap >= bestGap)
                continue;

            best = other;
            bestGap = gap;
        }

        if (best is not { } ally)
            return;

        stalk.Lures++;
        stalk.LureTo = ally;
        stalk.LureUntil = now + TimeSpan.FromSeconds(stalk.LureTime);
        stalk.NextLure = now + TimeSpan.FromSeconds(stalk.LureCooldown);
        _npc.SetBlackboard(ent, LureKey, On(ally));
        Howl(ent);
    }

    private void Howl(EntityUid uid)
    {
        if (TryComp<WGRemadeVoiceComponent>(uid, out var voice))
            _voice.Shout((uid, voice));
    }

    /// <summary>Keeps a lure pointed at whoever it runs for, and ends it when it gets there or has run long enough.</summary>
    private void RunLure(Entity<WGRemadeStalkComponent> ent, TimeSpan now)
    {
        var stalk = ent.Comp;
        if (stalk.LureUntil is not { } until)
            return;

        if (now >= until
            || stalk.LureTo is not { } ally
            || TerminatingOrDeleted(ally)
            || _mobState.IsDead(ally)
            || Vector2.Distance(_transform.GetWorldPosition(ally), _transform.GetWorldPosition(ent)) <= LureArrive)
        {
            EndLure(ent);
            return;
        }

        _npc.SetBlackboard(ent, LureKey, On(ally));
    }

    /// <summary>A place on the ally itself, so a walk there follows it as it moves.</summary>
    private static EntityCoordinates On(EntityUid ally)
    {
        return new EntityCoordinates(ally, Vector2.Zero);
    }

    private void EndLure(Entity<WGRemadeStalkComponent> ent)
    {
        if (ent.Comp.LureUntil == null)
            return;

        ent.Comp.LureUntil = null;
        ent.Comp.LureTo = null;
        if (!TryComp<HTNComponent>(ent, out var htn))
            return;

        htn.Blackboard.Remove<EntityCoordinates>(LureKey);
        // The walk took its destination when it started and would run on: a plan still on its way there is dropped.
        // Any other plan is left alone.
        if (htn.Plan is not { } plan || !RunsLure(plan))
            return;

        _htn.ShutdownTask(plan.CurrentOperator, htn.Blackboard, HTNOperatorStatus.Failed);
        _htn.ShutdownPlan(htn);
        htn.Plan = null;
        _htn.Replan(htn);
    }

    /// <summary>Whether a plan has a walk to the lure's place still ahead of it or under way.</summary>
    private static bool RunsLure(HTNPlan plan)
    {
        for (var i = plan.Index; i < plan.Tasks.Count; i++)
        {
            if (plan.Tasks[i].Operator is MoveToOperator { TargetKey: LureKey })
                return true;
        }

        return false;
    }

    /// <summary>Whether it is running for the others now.</summary>
    public bool IsLuring(EntityUid uid)
    {
        return TryComp<WGRemadeStalkComponent>(uid, out var stalk) && stalk.LureUntil != null;
    }

    /// <summary>Someone is pinned: every Remade near is told where, and those holding back stop.</summary>
    private void OnPinned(ref WGRemadePinnedEvent args)
    {
        if (TerminatingOrDeleted(args.Victim) || _mobState.IsDead(args.Victim))
            return;

        var radius = CompOrNull<WGRemadeStalkComponent>(args.Holder)?.PinCall ?? 20f;
        _near.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(args.Victim), radius, _near);
        foreach (var other in _near)
        {
            if (other.Owner == args.Holder || _mobState.IsDead(other) || !HasComp<MobSensesComponent>(other))
                continue;

            _senses.Report(other, args.Victim, at: Transform(args.Victim).Coordinates, alert: true);
            Spring(other);
        }
    }
}
