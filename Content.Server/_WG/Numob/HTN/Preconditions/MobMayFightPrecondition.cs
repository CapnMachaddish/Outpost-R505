using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks engagement rules. An attack order overrides them.</summary>
[NumobRequires]
public sealed partial class MobMayFightPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private MobCommandSystem _commands = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _commands = sysManager.GetEntitySystem<MobCommandSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_commands.AttackTarget(owner) != null || !_entManager.TryGetComponent<MobRulesComponent>(owner, out var rules))
            return true;

        if (rules.Engagement == MobEngagement.Never)
            return false;

        var ev = new MobMayFightEvent(owner, rules.Engagement);
        _entManager.EventBus.RaiseEvent(EventSource.Local, ref ev);
        if (ev.Allowed is { } allowed)
            return allowed;

        return rules.Engagement == MobEngagement.OnSight
               || _entManager.TryGetComponent<MobSensesComponent>(owner, out var senses)
               && senses.Threat != null && _timing.CurTime < senses.ThreatUntil;
    }
}
