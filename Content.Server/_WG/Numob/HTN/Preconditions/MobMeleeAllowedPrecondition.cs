using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Requires close range for ranged mobs that keep their distance.</summary>
[NumobRequires]
public sealed partial class MobMeleeAllowedPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobCombatSystem _combat = default!;
    private MobSensesSystem _senses = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _combat = sysManager.GetEntitySystem<MobCombatSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobKeepDistanceComponent>(owner, out var keep) || !_combat.HasGun(owner))
            return true;

        return _senses.Sense(owner) is { Hostile: not null } senses && senses.HostileDistance <= keep.Distance;
    }
}
