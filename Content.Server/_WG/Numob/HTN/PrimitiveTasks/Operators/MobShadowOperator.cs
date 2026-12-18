using Robust.Shared.Timing;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.Interaction;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Watch the pack's target from the assigned position.</summary>
[NumobRequires(typeof(MobPackComponent))]
public sealed partial class MobShadowOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private MobPackSystem _pack = default!;
    private NumobSystem _ai = default!;
    private SharedTransformSystem _transform = default!;


    /// <summary>Seconds the task runs.</summary>
    [DataField]
    public float Time = 1f;

    /// <summary>Distance from the slot within which the mob turns to face the target.</summary>
    [DataField]
    public float FaceWithin = 1f;

    /// <summary>Blackboard key of the end time.</summary>
    [DataField]
    public string Key = "ShadowTime";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _pack = sysManager.GetEntitySystem<MobPackSystem>();
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        blackboard.SetValue(Key, _timing.CurTime + TimeSpan.FromSeconds(Time));
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_pack.TryGetSlot(owner, out var slot, out var target))
            return HTNOperatorStatus.Finished;

        if (_timing.CurTime >= blackboard.GetValueOrDefault<TimeSpan>(Key, _entManager))
            return HTNOperatorStatus.Finished;

        var own = _transform.GetMapCoordinates(owner);
        if ((own.Position - slot.Position).Length() <= FaceWithin)
            _ai.Face(owner, (target.Position - own.Position).ToWorldAngle());

        return HTNOperatorStatus.Continuing;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<TimeSpan>(Key);
    }
}
