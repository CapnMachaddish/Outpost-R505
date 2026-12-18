using Content.Server.NPC.Components;
using Content.Server.NPC.Systems;
using Content.Server.Weapons.Melee;
using Content.Shared.Damage.Components;
using Content.Shared.Damage;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.NPC;
using Content.Shared._WG.MeleeCombat;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using System.Linq;

namespace Content.Server._WG.Numob;

/// <summary>Makes mobs in melee wind up heavy attacks and release them when the windup ends.</summary>
public sealed partial class MobHeavyAttackSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MeleeWeaponSystem _melee = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private RotateToFaceSystem _rotate = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMeleeCombatSystem _combat = default!;

    public override void Initialize()
    {
        base.Initialize();
        // A ready weapon is seen here before the melee task swings it.
        UpdatesBefore.Add(typeof(NPCCombatSystem));
    }

    /// <summary>Asks for a heavy attack at the target as soon as the weapon is ready, until the time.</summary>
    public void Want(Entity<MobHeavyAttackComponent?> ent, EntityUid target, TimeSpan until)
    {
        if (!Resolve(ent, ref ent.Comp, false) || TryStart(ent, target))
            return;

        ent.Comp.WantTarget = target;
        ent.Comp.WantUntil = until;
    }

    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        Release(now);

        var query =
            EntityQueryEnumerator<NPCMeleeCombatComponent, MobHeavyAttackComponent, WGMeleeCombatantComponent>();
        while (query.MoveNext(out var uid, out var npc, out var heavy, out var combatant))
        {
            // The roll waits for a moment the blow could start, so a weapon still cooling costs no try.
            if (combatant.WindupWeapon != null || now < heavy.NextTry || !Exists(npc.Target) || !Ready(uid, npc.Target))
                continue;

            var guarding = TryComp<WGMeleeCombatantComponent>(npc.Target, out var target) && target.Guarding;
            if (!guarding && !Safe(uid, heavy, npc.Target, now))
                continue;

            heavy.NextTry = now + heavy.Cooldown;
            if (!_random.Prob(guarding ? heavy.GuardChance : heavy.Chance) || !TryStart((uid, heavy), npc.Target))
                continue;

            if (guarding && TryComp<MobMeleeReactComponent>(uid, out var react) && _random.Prob(react.FeintChance))
                heavy.FeintAt =
                    combatant.WindupStart + (combatant.WindupEnd - combatant.WindupStart) * heavy.FeintShare;
        }
    }

    /// <summary>
    /// Whether a windup started now is unlikely to be broken: the target is open, looks away or has just swung, and
    /// no other hostile stands close.
    /// </summary>
    private bool Safe(EntityUid uid, MobHeavyAttackComponent heavy, EntityUid target, TimeSpan now)
    {
        if (TryComp<MobSensesComponent>(uid, out var senses))
        {
            foreach (var known in senses.Known)
            {
                if (known.Uid != target && known.Visible && known.Distance <= heavy.CrowdRange)
                    return false;
            }
        }

        if (_combat.IsExposed(target)
            || _combat.IsAttackLocked(target)
            || TryComp<StaminaComponent>(target, out var stamina) && stamina.Critical
            || !_combat.Faces(target, uid, heavy.FrontArc))
            return true;

        return !_melee.TryGetWeapon(target, out _, out var foe)
            || foe.NextAttack - now >= TimeSpan.FromSeconds(heavy.SafeTime);
    }

    /// <summary>Whether the mob's weapon is ready and the target is in its swing's reach.</summary>
    private bool Ready(EntityUid uid, EntityUid target)
    {
        return _melee.TryGetWeapon(uid, out var weapon, out var melee)
            && melee.NextAttack <= _timing.CurTime
            && (_transform.GetWorldPosition(target) - _transform.GetWorldPosition(uid)).Length()
            <= _combat.SwingRange(uid, weapon, melee.Range);
    }

    /// <summary>
    /// Starts a heavy windup at the target when it is in reach, the weapon is ready and no ally is in the arc.
    /// </summary>
    public bool TryStart(Entity<MobHeavyAttackComponent?> ent, EntityUid target)
    {
        if (!Resolve(ent, ref ent.Comp, false)
            || !TryComp<WGMeleeCombatantComponent>(ent, out var combatant)
            || combatant.WindupWeapon != null
            || !_melee.TryGetWeapon(ent, out var weapon, out var melee)
            || melee.NextAttack > _timing.CurTime)
            return false;

        var xform = Transform(ent);
        var position = _transform.GetWorldPosition(xform);
        var toTarget = _transform.GetWorldPosition(target) - position;
        var range = _combat.SwingRange(ent, weapon, melee.Range);
        if (toTarget.Length() > range)
            return false;

        var arc = _melee.ArcRayCast(position,
            toTarget.ToWorldAngle(),
            _combat.SwingAngle(ent, weapon, melee.Angle),
            range,
            xform.MapID,
            ent);
        if (AllyIn(ent, arc) || !_combat.TryStartWindup(ent, weapon))
            return false;

        ent.Comp.Target = target;
        ent.Comp.FeintAt = TimeSpan.Zero;
        _ai.TallyMelee(ent, MobMeleeStat.HeavyStarted);
        return true;
    }

    /// <summary>
    /// Turns each winding mob to its target, then feints or lands the blow at its moment. The melee task comes and
    /// goes during a windup, so this runs without it.
    /// </summary>
    private void Release(TimeSpan now)
    {
        var query = EntityQueryEnumerator<ActiveNPCComponent, MobHeavyAttackComponent, WGMeleeCombatantComponent,
            TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var heavy, out var combatant, out var xform))
        {
            if (combatant.WindupWeapon is not { } winding)
            {
                // A windup that ended with no outcome from here was broken by a blow or lapsed.
                if (heavy.Target is { } lost)
                {
                    if (now < combatant.WindupEnd)
                        Outcome((uid, heavy), MobMeleeStat.HeavyBroken, MobDecisionKind.HeavyBroken, lost);
                    else
                        Outcome((uid, heavy), MobMeleeStat.HeavyLapsed, MobDecisionKind.HeavyLapsed, lost);
                }

                if (heavy.WantTarget is { } wanted
                    && (now > heavy.WantUntil || !Exists(wanted)
                        || TryStart((uid, heavy), wanted)))
                    heavy.WantTarget = null;

                continue;
            }

            if (heavy.Target is not { } target
                || !Exists(target)
                || !_melee.TryGetWeapon(uid, out var weapon, out var melee)
                || weapon != winding)
                continue;

            var position = _transform.GetWorldPosition(xform);
            var toTarget = _transform.GetWorldPosition(target) - position;
            if (toTarget.LengthSquared() > 1e-6f)
                _rotate.TryFaceAngle(uid, toTarget.ToWorldAngle(), xform);

            if (heavy.FeintAt != TimeSpan.Zero)
            {
                if (now < heavy.FeintAt)
                    continue;

                // A feint that is refused leaves the windup to land as a real blow.
                heavy.FeintAt = TimeSpan.Zero;
                _combat.GuardKey(uid, true);
                if (combatant.WindupWeapon == null)
                    Outcome((uid, heavy), MobMeleeStat.HeavyFeinted, MobDecisionKind.MeleeFeint, target);

                continue;
            }

            if (now < combatant.WindupEnd)
                continue;

            var range = _combat.SwingRange(uid, weapon, melee.Range);
            if (toTarget.Length() > range + heavy.AbortMargin)
            {
                _combat.EndWindup((uid, combatant));
                Outcome((uid, heavy), MobMeleeStat.HeavyDropped, MobDecisionKind.HeavyDropped, target);
                continue;
            }

            var targets = _melee.ArcRayCast(position,
                toTarget.ToWorldAngle(),
                _combat.SwingAngle(uid, weapon, melee.Angle),
                range,
                xform.MapID,
                uid).ToList();
            if (AllyIn(uid, targets))
            {
                _combat.EndWindup((uid, combatant));
                Outcome((uid, heavy), MobMeleeStat.HeavyDropped, MobDecisionKind.HeavyDropped, target);
                continue;
            }

            var aimed = targets.Contains(target);
            var before = CompOrNull<DamageableComponent>(target)?.TotalDamage;
            if (!_melee.AttemptHeavyAttack(uid, weapon, melee, targets, new EntityCoordinates(target, default)))
                continue;

            if (!aimed)
                Outcome((uid, heavy), MobMeleeStat.HeavyWhiffed, MobDecisionKind.HeavyWhiffed, target);
            else if (CompOrNull<DamageableComponent>(target)?.TotalDamage > before)
                Outcome((uid, heavy), MobMeleeStat.HeavyHurt, MobDecisionKind.HeavyHurt, target);
            else
                Outcome((uid, heavy), MobMeleeStat.HeavyStopped, MobDecisionKind.HeavyStopped, target);
        }
    }

    /// <summary>Counts and records how a windup ended, and forgets its target.</summary>
    private void Outcome(Entity<MobHeavyAttackComponent> ent, MobMeleeStat stat, MobDecisionKind kind, EntityUid target)
    {
        ent.Comp.Target = null;
        _ai.TallyMelee(ent, stat);
        if (Exists(target))
            _ai.Log(ent, kind, _transform.GetMapCoordinates(target));
    }

    /// <summary>Whether an ally of the mob that isn't dead, downed included, is in a swing's arc.</summary>
    private bool AllyIn(EntityUid uid, IEnumerable<EntityUid> arc)
    {
        foreach (var hit in arc)
        {
            if (!_mobState.IsDead(hit) && _ai.IsAlly(uid, hit))
                return true;
        }

        return false;
    }
}
