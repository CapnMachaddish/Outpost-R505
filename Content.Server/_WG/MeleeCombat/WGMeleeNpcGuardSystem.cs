using Content.Server.NPC.HTN;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Damage.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.MeleeCombat;

/// <summary>
/// NPC fighters read telegraphs: one that can see a heavy blow wound up at it turns and raises guard, after a moment's
/// reaction, until the blow has passed, if it has the stamina to spare. One that takes a run of light blows guards
/// against them for a moment too. It guards but never parries.
/// </summary>
public sealed partial class WGMeleeNpcGuardSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMeleeCombatSystem _combat = default!;

    /// <summary>Seconds between checks; a windup lasts several of them.</summary>
    private const float Interval = 0.1f;

    /// <summary>Stamina damage past which an NPC saves its stamina instead of guarding.</summary>
    private const float MaxStaminaDamage = 60f;

    /// <summary>Degrees in front of an NPC in which it sees a windup; blows from behind catch it unguarded.</summary>
    private const float VisionArc = 180f;

    /// <summary>How far into a windup an NPC reacts to it: each NPC picks its own moment in this range per windup.</summary>
    private static readonly TimeSpan MinReaction = TimeSpan.FromSeconds(0.2);
    private static readonly TimeSpan MaxReaction = TimeSpan.FromSeconds(0.4);

    /// <summary>How long after a blow lands an NPC keeps its guard up.</summary>
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(0.4);

    /// <summary>Light blows in a row that make an NPC guard against them.</summary>
    private const int LightHitsToGuard = 3;

    /// <summary>How long a run of light blows is remembered.</summary>
    private static readonly TimeSpan LightHitMemory = TimeSpan.FromSeconds(3);

    /// <summary>How long an NPC holds guard against light blows.</summary>
    private static readonly TimeSpan LightGuardTime = TimeSpan.FromSeconds(1.2);

    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMeleeCombatantComponent, AttackedEvent>(OnAttacked);
    }

    /// <summary>
    /// Counts light blows that land on an NPC from someone it can see; the third in a row has it turn and guard for a
    /// moment. Blows from behind don't count, so a flank stays a flank.
    /// </summary>
    private void OnAttacked(Entity<WGMeleeCombatantComponent> ent, ref AttackedEvent args)
    {
        // A released heavy is the windup reaction's business.
        if (TryComp<WGMeleeCombatantComponent>(args.User, out var striker) && striker.Releasing || !IsNpc(ent) ||
            !_combat.Faces(ent, args.User, VisionArc))
            return;

        var now = _timing.CurTime;
        if (now >= ent.Comp.NpcLightHitsUntil)
            ent.Comp.NpcLightHits = 0;
        ent.Comp.NpcLightHits++;
        ent.Comp.NpcLightHitsUntil = now + LightHitMemory;
        if (ent.Comp.NpcLightHits < LightHitsToGuard || ent.Comp.Guarding || !CanGuard(ent))
            return;

        ent.Comp.NpcLightHits = 0;
        Guard(ent, args.User, now + LightGuardTime, false);
    }

    private bool IsNpc(EntityUid uid)
    {
        return HasComp<HTNComponent>(uid) && !HasComp<ActorComponent>(uid);
    }

    private bool CanGuard(EntityUid npc)
    {
        return _combat.CanFight(npc) &&
               !(TryComp<StaminaComponent>(npc, out var stamina) && stamina.StaminaDamage > MaxStaminaDamage);
    }

    /// <summary>Turns an NPC to face its attacker and raises a reflex guard until <paramref name="until"/>.</summary>
    private void Guard(Entity<WGMeleeCombatantComponent> npc, EntityUid attacker, TimeSpan until, bool heavy)
    {
        var attempt = new WGNpcGuardAttemptEvent(attacker, heavy);
        RaiseLocalEvent(npc, ref attempt);
        if (attempt.Cancelled)
            return;

        var toward = _transform.GetWorldPosition(attacker) - _transform.GetWorldPosition(npc);
        if (toward.LengthSquared() > 1e-6f)
            _transform.SetWorldRotation(npc, toward.ToWorldAngle());

        if (_combat.TryRaiseGuard(npc, parry: false))
            npc.Comp.NpcGuardUntil = until;
    }

    /// <summary>
    /// An NPC's reaction time to one windup: fixed for that pair, so it doesn't reroll every check, but different from
    /// one windup to the next so a feint can't be timed to the tick.
    /// </summary>
    private static TimeSpan Reaction(EntityUid npc, TimeSpan windupStart)
    {
        var roll = (uint) HashCode.Combine(npc, windupStart.Ticks) % 1000u / 999f;
        return MinReaction + (MaxReaction - MinReaction) * roll;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < Interval)
            return;

        _accumulator -= Interval;
        var now = _timing.CurTime;

        var guards = EntityQueryEnumerator<WGMeleeCombatantComponent, HTNComponent>();
        while (guards.MoveNext(out var uid, out var combatant, out _))
        {
            if (combatant.Guarding && combatant.NpcGuardUntil != TimeSpan.Zero && now >= combatant.NpcGuardUntil)
            {
                combatant.NpcGuardUntil = TimeSpan.Zero;
                _combat.LowerGuard(uid);
            }
        }

        var attackers = EntityQueryEnumerator<WGMeleeCombatantComponent>();
        while (attackers.MoveNext(out var attacker, out var winding))
        {
            if (winding.WindupWeapon is not { } weapon || now - winding.WindupStart < MinReaction)
                continue;

            var range = TryComp<MeleeWeaponComponent>(weapon, out var melee) ? melee.Range + 0.5f : 2f;
            foreach (var npc in _lookup.GetEntitiesInRange<WGMeleeCombatantComponent>(Transform(attacker).Coordinates, range))
            {
                if (npc.Owner == attacker || npc.Comp.Guarding || !IsNpc(npc) ||
                    now - winding.WindupStart < Reaction(npc, winding.WindupStart) || !CanGuard(npc) ||
                    !_combat.Faces(npc, attacker, VisionArc))
                    continue;

                Guard(npc, attacker, winding.WindupEnd + Linger, true);
            }
        }
    }
}
