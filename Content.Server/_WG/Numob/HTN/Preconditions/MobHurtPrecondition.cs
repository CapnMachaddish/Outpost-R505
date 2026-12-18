using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Compares damage to the incapacitation threshold.</summary>
[NumobRequires]
public sealed partial class MobHurtPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    private NumobSystem _ai = default!;

    /// <summary>Share of the incapacitation threshold, from 0 to 1.</summary>
    [DataField]
    public float Above;

    /// <summary>Use the mob's combat or safe treatment threshold when specified.</summary>
    [DataField]
    public bool? UnderFire;

    /// <summary>Met when the mob is at or below the share instead.</summary>
    [DataField]
    public bool Invert;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var threshold = Above;
        if (UnderFire is { } combat && _entManager.TryGetComponent<MobItemUseComponent>(owner, out var use))
            threshold = combat ? use.CombatTreatment : use.SafeTreatment;
        var met = _ai.Hurt(owner) > threshold;
        return met != Invert;
    }
}
