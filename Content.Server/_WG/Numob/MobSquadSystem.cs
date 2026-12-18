using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Random;
using Robust.Shared.Utility;
using Robust.Shared.Timing;
using Content.Shared.Interaction.Events;
using Robust.Shared.Player;

namespace Content.Server._WG.Numob;

/// <summary>
/// Forms squads of one group (<see cref="MobGroupSystem"/>) with roles, confidence, retreats, shared sightings and
/// orders, and gates melee attacks with attack slots.
/// </summary>
public sealed partial class MobSquadSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobCombatSystem _combat = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private readonly Dictionary<EntityUid, List<EntityUid>> _holders = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        SubscribeLocalEvent<MobSquadComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MobSquadComponent, AttackAttemptEvent>(OnAttackAttempt);
        InitializeGroups();
    }

    private void OnAttackAttempt(EntityUid uid, MobSquadComponent squad, AttackAttemptEvent args)
    {
        // A gun shot asks with no target. Only melee swings take a slot.
        if (args.Target == null
            || !squad.Melee
            || !_ai.Running
            || HasComp<ActorComponent>(uid)
            || _senses.Sense(uid) is not { Allies: > 0, Hostile: { } target }
            || args.Target is { } attacked && attacked != target
            || _senses.IsRushed(uid))
            return;

        Take((uid, squad), target);
        if (!Holds((uid, squad), target))
            args.Cancel();
    }

    private void OnShutdown(Entity<MobSquadComponent> ent, ref ComponentShutdown args)
    {
        Release(ent);
        Leave(ent);
        _registry.Untrack(ent);
    }

    /// <summary>Whether the mob holds or may take an attack slot on the target.</summary>
    public bool CanHold(Entity<MobSquadComponent> ent, EntityUid target)
    {
        var squad = ent.Comp;
        var now = _timing.CurTime;
        if (squad.SlotTarget == target && now < squad.SlotUntil)
            return true;

        if (ent.Comp.Role is MobSquadRole.Rest or MobSquadRole.FallBack)
            return false;

        var capacity = Math.Max(1, squad.AttackSlots);
        var holding = 0;
        if (_holders.TryGetValue(target, out var holders))
        {
            foreach (var holder in holders)
            {
                if (holder != ent.Owner && IsHolding(holder, target, now))
                    holding++;
            }
        }

        if (holding >= capacity)
            return false;

        return now >= squad.RestUntil || holding < capacity - 1;
    }

    /// <summary>Whether the mob holds an attack slot on the target.</summary>
    public bool Holds(Entity<MobSquadComponent> ent, EntityUid target)
    {
        return ent.Comp.SlotTarget == target && _timing.CurTime < ent.Comp.SlotUntil;
    }

    /// <summary>Takes an attack slot on the target for a random time if one is free.</summary>
    public void Take(Entity<MobSquadComponent> ent, EntityUid target)
    {
        var squad = ent.Comp;
        var now = _timing.CurTime;
        if (Holds(ent, target) || !CanHold(ent, target))
            return;

        Release(ent);

        var holders = _holders.GetOrNew(target);
        holders.RemoveAll(holder => !IsHolding(holder, target, now));
        holders.Add(ent);

        squad.SlotTarget = target;
        squad.SlotUntil = now + TimeSpan.FromSeconds(_random.NextFloat(squad.SlotMin, squad.SlotMax));
        squad.RestUntil = squad.SlotUntil + TimeSpan.FromSeconds(_random.NextFloat(squad.RestMin, squad.RestMax));
    }

    /// <summary>Ends the mob's attack slot early and starts its rest.</summary>
    public void EndBurst(EntityUid uid)
    {
        var now = _timing.CurTime;
        if (!TryComp<MobSquadComponent>(uid, out var squad) || squad.SlotTarget == null || now >= squad.SlotUntil)
            return;

        squad.RestUntil = now + (squad.RestUntil - squad.SlotUntil);
        squad.SlotUntil = now;
    }

    private bool IsHolding(EntityUid holder, EntityUid target, TimeSpan now)
    {
        return TryComp<MobSquadComponent>(holder, out var squad)
            && squad.SlotTarget == target
            && now < squad.SlotUntil
            && _mobState.IsAlive(holder);
    }

    /// <summary>Gives up the mob's attack slot.</summary>
    private void Release(Entity<MobSquadComponent> ent)
    {
        if (ent.Comp.SlotTarget is not { } target)
            return;

        ent.Comp.SlotTarget = null;
        if (!_holders.TryGetValue(target, out var holders))
            return;

        holders.Remove(ent);
        if (holders.Count == 0)
            _holders.Remove(target);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _holders.Clear();
        _roster.Clear();
        _fallen.Clear();
    }
}
