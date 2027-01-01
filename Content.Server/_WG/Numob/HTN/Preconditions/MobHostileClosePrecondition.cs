using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks whether a hostile is too close.</summary>
public sealed partial class MobHostileClosePrecondition : HTNPrecondition, INumobRequirements
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobCombatSystem _combat = default!;
    private MobSensesSystem _senses = default!;

    /// <summary>Met instead when no hostile is that close.</summary>
    [DataField]
    public bool Invert;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _combat = sysManager.GetEntitySystem<MobCombatSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var met = _entManager.TryGetComponent<MobKeepDistanceComponent>(owner, out var keep)
            && _senses.Sense(owner) is { Hostile: not null } senses
            && senses.HostileDistance <= _combat.KeepDistance(owner, keep);
        return met != Invert;
    }

    public void GetRequirements(List<Type> required)
    {
        if (Invert)
            return;

        required.Add(typeof(MobKeepDistanceComponent));
        required.Add(typeof(MobSensesComponent));
    }
}
