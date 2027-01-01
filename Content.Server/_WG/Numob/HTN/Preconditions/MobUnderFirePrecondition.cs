using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks suppression and recent threats.</summary>
[NumobRequires]
public sealed partial class MobUnderFirePrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private MobMoraleSystem _morale = default!;

    /// <summary>Suppression above which the mob counts as under fire.</summary>
    [DataField]
    public float Suppression = 0.05f;

    /// <summary>Met when the mob is not under fire instead.</summary>
    [DataField]
    public bool Invert;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _morale = sysManager.GetEntitySystem<MobMoraleSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var met = _morale.GetSuppression(owner) > Suppression
            || _entManager.TryGetComponent<MobSensesComponent>(owner, out var senses)
                && _timing.CurTime < senses.ThreatUntil;
        return met != Invert;
    }
}
