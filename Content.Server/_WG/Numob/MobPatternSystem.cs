using Content.Server._WG.Fauna;
using Content.Server.NPC.HTN;
using Content.Shared.Mobs;
using Content.Shared.Movement.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Runs a single pattern step at a time. Only execution commits a roll or advances the cursor.</summary>
public sealed class MobPatternSystem : EntitySystem
{
    [Dependency] private FaunaAbilitiesSystem _abilities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobHazardSystem _hazards = default!;

    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobPatternComponent, MobPatternSignalEvent>(OnSignal);
        SubscribeLocalEvent<MobPatternComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<MobPatternComponent, MobStandDownEvent>((Entity<MobPatternComponent> ent, ref MobStandDownEvent _) => Reset(ent));
        SubscribeLocalEvent<MobPatternComponent, MobTraitsRemovedEvent>((Entity<MobPatternComponent> ent, ref MobTraitsRemovedEvent _) => Reset(ent));
        SubscribeLocalEvent<MobPatternComponent, PlayerAttachedEvent>((Entity<MobPatternComponent> ent, ref PlayerAttachedEvent _) => Reset(ent));
        SubscribeLocalEvent<MobPatternComponent, MobStateChangedEvent>((Entity<MobPatternComponent> ent, ref MobStateChangedEvent args) =>
        {
            if (args.NewMobState != MobState.Alive)
                Reset(ent);
        });
    }

    private void OnSpeed(Entity<MobPatternComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Target == null || ent.Comp.Phase >= ent.Comp.Phases.Count)
            return;

        var speed = ent.Comp.Phases[ent.Comp.Phase].Speed;
        args.ModifySpeed(speed, speed);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobPatternComponent>();
        while (query.MoveNext(out var uid, out var state))
        {
            if (state.Target == null)
                continue;

            if (TryComp<MobSensesComponent>(uid, out var senses) && senses.HostileVisible
                && senses.Hostile is { } target && !TerminatingOrDeleted(target))
                state.LastContact = now;
            else if (now - state.LastContact >= state.ResetAfter)
                Reset((uid, state));
        }
    }

    /// <summary>Cancel an interrupted cast without refunding cooldowns or skipping recovery.</summary>
    public void Interrupt(EntityUid uid)
    {
        if (!TryComp<MobPatternComponent>(uid, out var state) || state.Target == null)
            return;

        state.ExecuteAt = null;
        state.Pending = null;
        _abilities.InterruptPattern(uid);
    }

    private void Reset(Entity<MobPatternComponent> ent)
    {
        var state = ent.Comp;
        state.Signal = null;
        if (state.Target == null)
            return;

        Interrupt(ent);
        state.Phase = state.Step = 0;
        state.Target = null;
        state.Ready = state.Started = state.LastContact = TimeSpan.Zero;
        _speed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnSignal(Entity<MobPatternComponent> ent, ref MobPatternSignalEvent args) =>
        ent.Comp.Signal = args.Signal;

    /// <summary>The last matching phase wins, even when damage crosses several thresholds.</summary>
    public int Phase(Entity<MobPatternComponent> mob)
    {
        var state = mob.Comp;
        for (var i = state.Phases.Count - 1; i > state.Phase; i--)
        {
            var phase = state.Phases[i];
            if (phase.Signal != null && state.Signal != phase.Signal
                || phase.After > TimeSpan.Zero && (state.Target == null || _timing.CurTime - state.Started < phase.After)
                || phase.InHazard is { } hazard && _hazards.InHazard(mob.Owner) != hazard
                || phase.HealthAtMost is { } threshold && _abilities.HealthLeft(mob) > threshold)
                continue;

            return i;
        }

        return state.Phase;
    }

    /// <summary>Preview the current step or perform it. Recovery survives interrupts and phase changes.</summary>
    public HTNOperatorStatus Tick(EntityUid owner, EntityUid target, bool preview)
    {
        if (!TryComp<MobPatternComponent>(owner, out var state) || state.Phases.Count == 0
            || TerminatingOrDeleted(target) || !TryComp<MobSensesComponent>(owner, out var senses)
            || senses.Hostile != target || !senses.HostileVisible)
            return HTNOperatorStatus.Failed;

        var now = _timing.CurTime;
        if (now < state.Ready)
            return Recovery(owner, state, preview);

        var index = Phase((owner, state));
        var phase = state.Phases[index];
        var restart = index != state.Phase || state.Target != target;
        var step = restart ? 0 : state.Step;
        if (!preview && restart)
        {
            Interrupt(owner);
            if (state.Target == null)
                state.Started = now;
            state.LastContact = now;
            state.Target = target;
            state.Phase = index;
            state.Step = step;
            _speed.RefreshMovementSpeedModifiers(owner);
        }

        if (step >= phase.Steps.Count)
            return HTNOperatorStatus.Failed;

        var current = phase.Steps[step];
        var selected = state.Pending;
        if (!restart && state.ExecuteAt is { } at)
        {
            if (preview || now < at)
                return HTNOperatorStatus.Continuing;

            state.ExecuteAt = null;
            state.Pending = null;
        }
        else
        {
            selected = Choose(owner, target, current, preview);
            if (selected == null && current.Actions.Count > 0)
                return HTNOperatorStatus.Failed;
            if (preview)
                return HTNOperatorStatus.Continuing;

            if (current.Telegraph is { } cue)
                EntityManager.SpawnAttachedTo(cue, Transform(owner).Coordinates);
            if (current.Sound is { } sound)
                _audio.PlayPvs(sound, owner);
            if (current.Windup > TimeSpan.Zero)
            {
                state.Pending = selected;
                state.ExecuteAt = now + current.Windup;
                return HTNOperatorStatus.Continuing;
            }
        }

        if (selected != null && !_abilities.TryAbility(owner, target, selected))
            return HTNOperatorStatus.Failed;
        if (current.Effect is { } effect)
            EntityManager.SpawnAttachedTo(effect, Transform(owner).Coordinates);

        var hold = CompOrNull<FaunaAbilitiesComponent>(owner)?.HoldUntil ?? TimeSpan.Zero;
        state.Ready = (hold > now ? hold : now) + current.Recovery;
        state.Step = phase.Loop && step + 1 == phase.Steps.Count ? 0 : step + 1;
        return state.Ready > now ? Recovery(owner, state, false) : HTNOperatorStatus.Finished;
    }

    private HTNOperatorStatus Recovery(EntityUid owner, MobPatternComponent state, bool preview)
    {
        if (!state.Phases[state.Phase].MoveDuringRecovery
            || CompOrNull<FaunaAbilitiesComponent>(owner)?.HoldUntil > _timing.CurTime)
            return HTNOperatorStatus.Continuing;

        // Yield to the usual pursuit and melee branches between casts.
        return preview ? HTNOperatorStatus.Failed : HTNOperatorStatus.Finished;
    }

    private EntProtoId? Choose(EntityUid owner, EntityUid target, MobPatternStep step, bool preview)
    {
        long total = 0;
        EntProtoId? selected = null;
        foreach (var (action, weight) in step.Actions)
        {
            if (weight <= 0 || !_abilities.TryAbility(owner, target, action, preview: true))
                continue;
            if (preview)
                return action;

            total += weight;
            if (selected == null || _random.NextDouble() * total < weight)
                selected = action;
        }

        return selected;
    }
}
