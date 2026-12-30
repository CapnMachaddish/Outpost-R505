using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Slippery;
using Content.Shared.StepTrigger.Components;

namespace Content.Server.NPC.Systems;

/// <summary>
/// Numob mobs out of a fight walk rather than run on a quiet search, and, when hazard-aware, past a slippery puddle they
/// would slip in at a run.
/// </summary>
public sealed partial class NPCSteeringSystem
{
    /// <summary>How near a slippery puddle must be for a mob to slow to a walk.</summary>
    private const float MobSlipRange = 2f;

    /// <summary>How long a mob's look for puddles holds before it looks again.</summary>
    private static readonly TimeSpan MobSlipRecheck = TimeSpan.FromSeconds(0.25);

    private readonly Dictionary<EntityUid, (TimeSpan Until, bool Near)> _mobSlipNear = new();
    private readonly HashSet<Entity<SlipperyComponent>> _mobSlippery = new();

    /// <summary>
    /// Turns a mob's run into a walk on a quiet search, an unhurried walk such as a patrol or near a puddle, while it
    /// isn't fighting.
    /// </summary>
    private void MobWalk(EntityUid uid, InputMoverComponent mover)
    {
        // Cleared before any return, so turning numob off or ending a walk leaves no walk input behind.
        mover.CurTickWalkMovement = Vector2.Zero;
        if (!_numob.Running || mover.CurTickSprintMovement == Vector2.Zero)
            return;

        // A mob whose footwork says so walks the last tiles to its hostile.
        if (TryComp<MobMeleeFootworkComponent>(uid, out var footwork)
            && footwork.WalkRange > 0f
            && TryComp<MobSensesComponent>(uid, out var senses)
            && senses.Hostile != null
            && senses.HostileDistance <= footwork.WalkRange)
        {
            mover.CurTickWalkMovement = mover.CurTickSprintMovement;
            mover.CurTickSprintMovement = Vector2.Zero;
            return;
        }

        if (HasComp<NPCRangedCombatComponent>(uid)
            || HasComp<NPCMeleeCombatComponent>(uid)
            || !SearchWalks(uid) && !Strolls(uid) && !(HasComp<MobHazardComponent>(uid) && IsSlipNear(uid)))
            return;

        mover.CurTickWalkMovement = mover.CurTickSprintMovement;
        mover.CurTickSprintMovement = Vector2.Zero;
    }

    /// <summary>Whether the mob's plan is an unhurried walk (<see cref="IMobStroll"/>) and it senses no hostile or threat.</summary>
    private bool Strolls(EntityUid uid)
    {
        if (!TryComp<HTNComponent>(uid, out var htn) || htn.Plan is not { } plan
            || !TryComp<MobSensesComponent>(uid, out var senses) || senses.Hostile != null
            || _timing.CurTime < senses.ThreatUntil)
            return false;

        foreach (var task in plan.Tasks)
        {
            if (task.Operator is IMobStroll)
                return true;
        }

        return false;
    }

    /// <summary>Whether the mob is on a walking search and senses no hostile.</summary>
    private bool SearchWalks(EntityUid uid)
    {
        return TryComp<MobSearchComponent>(uid, out var search)
            && search.Walking
            && _timing.CurTime < search.Until
            && !(TryComp<MobSensesComponent>(uid, out var senses) && senses.Hostile != null);
    }

    /// <summary>Whether a slippery thing that a running mob would slip on, and a walking one would not, is near it.</summary>
    private bool IsSlipNear(EntityUid uid)
    {
        var now = _timing.CurTime;
        if (_mobSlipNear.TryGetValue(uid, out var cached) && cached.Until > now)
            return cached.Near;

        var hasSpeed = TryComp<MovementSpeedModifierComponent>(uid, out var speed);
        var walk = hasSpeed ? speed!.CurrentWalkSpeed : MovementSpeedModifierComponent.DefaultBaseWalkSpeed;
        var run = hasSpeed ? speed!.CurrentSprintSpeed : MovementSpeedModifierComponent.DefaultBaseSprintSpeed;
        var near = false;
        _mobSlippery.Clear();
        _lookup.GetEntitiesInRange(Transform(uid).Coordinates, MobSlipRange, _mobSlippery);
        foreach (var slippery in _mobSlippery)
        {
            if (TryComp<StepTriggerComponent>(slippery, out var trigger) && trigger.Active
                && trigger.RequiredTriggeredSpeed > walk && trigger.RequiredTriggeredSpeed <= run)
            {
                near = true;
                break;
            }
        }

        // Entries of mobs that died or left are dropped as the table grows.
        if (_mobSlipNear.Count > 256)
            _mobSlipNear.Clear();
        _mobSlipNear[uid] = (now + MobSlipRecheck, near);
        return near;
    }
}
