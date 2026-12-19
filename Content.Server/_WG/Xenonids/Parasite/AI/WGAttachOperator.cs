using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared._WG.Xenonids.Parasite;
using Content.Shared.DoAfter;

namespace Content.Server._WG.Xenonids.Parasite.AI;

/// <summary>HTN operator with which a facehugger climbs onto the downed or nested host it has reached, as a player's does on Use.</summary>
[NumobRequires]
public sealed partial class WGAttachOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private SharedXenoParasiteSystem _parasites = default!;

    [DataField(required: true)]
    public string TargetKey = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _parasites = sysManager.GetEntitySystem<SharedXenoParasiteSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager)
            && _entManager.TryGetComponent<XenoParasiteComponent>(owner, out var parasite))
            _parasites.TryAttach((owner, parasite), target);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        return _entManager.HasComponent<ActiveDoAfterComponent>(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner))
            ? HTNOperatorStatus.Continuing
            : HTNOperatorStatus.Finished;
    }
}
