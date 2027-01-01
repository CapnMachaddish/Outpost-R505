using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks the mob's alert level (<see cref="MobSensesComponent.AlertLevel"/>) against a range.</summary>
[NumobRequires(typeof(MobSensesComponent))]
public sealed partial class MobAlertLevelPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;

    /// <summary>The calmest level that meets it.</summary>
    [DataField]
    public MobAlertLevel Min = MobAlertLevel.Calm;

    /// <summary>The most alert level that meets it.</summary>
    [DataField]
    public MobAlertLevel Max = MobAlertLevel.Engaged;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return _entManager.TryGetComponent<MobSensesComponent>(owner, out var senses)
            && senses.AlertLevel >= Min
            && senses.AlertLevel <= Max;
    }
}
