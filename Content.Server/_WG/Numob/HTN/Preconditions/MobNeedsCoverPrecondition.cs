using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks whether pressure, low ammo or a blocked shot warrants cover.</summary>
[NumobRequires(typeof(MobCoverComponent))]
public sealed partial class MobNeedsCoverPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private NumobSystem _ai = default!;
    private MobCombatSystem _combat = default!;
    private MobAimSystem _aim = default!;
    private MobCoverSystem _cover = default!;
    private MobInventorySystem _inventory = default!;
    private MobMoraleSystem _morale = default!;
    private MobSensesSystem _senses = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _combat = sysManager.GetEntitySystem<MobCombatSystem>();
        _aim = sysManager.GetEntitySystem<MobAimSystem>();
        _cover = sysManager.GetEntitySystem<MobCoverSystem>();
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
        _morale = sysManager.GetEntitySystem<MobMoraleSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobCoverComponent>(owner, out var cover))
            return false;

        if (!_combat.HasGun(owner) && (_timing.CurTime < cover.NoCoverUntil || !ChargeHopeless(owner, cover)))
            return false;

        // It left cover because it had a shot: it takes that shot before cover is weighed again.
        if (_timing.CurTime < cover.FireUntil && _senses.Sense(owner) is not { Blinded: true })
            return false;

        if (_morale.GetState(owner) >= MobMoraleState.Cover)
            return true;

        // Flashed or blinded with a fight on: get behind something until it can see again.
        if (_senses.Sense(owner) is { Blinded: true } blind
            && (blind.Hostile != null || _timing.CurTime < blind.ThreatUntil))
            return true;

        if (_senses.Sense(owner) is not { Hostile: not null } senses)
            return false;

        if (_senses.IsRushed(owner) || _combat.StandsAndFires(owner) || _senses.IsLeaving(owner))
            return false;

        if (senses.Threat is { } threat
            && _timing.CurTime < senses.ThreatUntil
            && _combat.HasGun(threat)
            && !_combat.HasClearShot(owner, threat))
            return true;

        if (senses.Guns > 0
            && _aim.IsBlocked(owner)
            && (_morale.GetSuppression(owner) > cover.BlockedCoverSuppression
                || _timing.CurTime < senses.ThreatUntil
                || _ai.Hurt(owner) > cover.BlockedCoverHurt))
            return true;

        return _cover.WantsCover((owner, cover), senses)
            || cover.WhenGunEmpty && (_combat.HasEmptyGun(owner) && !_inventory.CanReload(owner) || _inventory.NeedsCoverToReload(owner));
    }

    /// <summary>Whether a mob with no gun is too far from an armed target to charge it.</summary>
    private bool ChargeHopeless(EntityUid owner, MobCoverComponent cover)
    {
        return _senses.Sense(owner) is { Hostile: not null, Guns: > 0 } senses
            && senses.HostileDistance > cover.ChargeDistance;
    }
}
