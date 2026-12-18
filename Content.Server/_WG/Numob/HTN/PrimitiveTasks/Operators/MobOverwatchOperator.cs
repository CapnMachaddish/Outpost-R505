using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Watch the approach to a known threat.</summary>
[NumobRequires(typeof(MobOverwatchComponent))]
public sealed partial class MobOverwatchOperator : MobOperator
{
    /// <summary>The hostile being covered.</summary>
    public const string TargetKey = "OverwatchTarget";

    [Dependency] private IEntityManager _entManager = default!;
    private MobInventorySystem _inventory = default!;
    private MobOverwatchSystem _overwatch = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
        _overwatch = sysManager.GetEntitySystem<MobOverwatchSystem>();
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_overwatch.PickTarget(owner) is not { } target)
            return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((false, null));

        return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>(
            (true, new Dictionary<string, object> { { TargetKey, target } }));
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager)
            || !_entManager.TryGetComponent<MobOverwatchComponent>(owner, out var comp))
            return;

        _overwatch.Cover((owner, comp), target);
        if (_inventory.TryDraw(owner))
            _inventory.TryReady(owner);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager)
            || !_entManager.TryGetComponent<MobOverwatchComponent>(owner, out var comp))
            return HTNOperatorStatus.Failed;

        return _overwatch.Hold((owner, comp), target) ? HTNOperatorStatus.Continuing : HTNOperatorStatus.Finished;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<EntityUid>(TargetKey);
    }
}
