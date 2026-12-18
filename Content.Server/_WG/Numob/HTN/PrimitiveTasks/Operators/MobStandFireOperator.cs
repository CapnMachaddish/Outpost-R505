using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.CombatMode;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Fire from the current position for a limited time.</summary>
[NumobRequires(typeof(MobKeepDistanceComponent))]
public sealed partial class MobStandFireOperator : MobOperator, IHtnConditionalShutdown
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private NumobSystem _ai = default!;
    private MobCombatSystem _combat = default!;
    private SharedTransformSystem _transform = default!;

    /// <summary>When the mob stops firing.</summary>
    [DataField]
    public HTNPlanState ShutdownState { get; private set; } = HTNPlanState.TaskFinished;

    /// <summary>Blackboard key of the target to fire at.</summary>
    [DataField(required: true)]
    public string TargetKey = default!;

    /// <summary>Blackboard key of when the stand ends.</summary>
    [DataField]
    public string TimerKey = "StandFireTimer";

    /// <summary>The mob stops standing and firing after this many seconds and thinks again.</summary>
    [DataField]
    public float Timeout = 6f;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _combat = sysManager.GetEntitySystem<MobCombatSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        return Plan(blackboard.TryGetValue<EntityUid>(TargetKey, out _, _entManager), null);
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var ranged = _entManager.EnsureComponent<NPCRangedCombatComponent>(owner);
        ranged.Target = blackboard.GetValue<EntityUid>(TargetKey);
        if (blackboard.TryGetValue<float>(NPCBlackboard.RotateSpeed, out var rotSpeed, _entManager))
            ranged.RotationSpeed = new Angle(rotSpeed);

        if (_entManager.TryGetComponent<MobKeepDistanceComponent>(owner, out var keep))
            keep.StandFarSince = TimeSpan.Zero;

        blackboard.SetValue(TimerKey, _timing.CurTime + TimeSpan.FromSeconds(Timeout));
        _ai.Log(owner, MobDecisionKind.StandFire);
    }

    /// <summary>Leaves combat mode and clears the target and timer.</summary>
    public void ConditionalShutdown(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        _entManager.System<SharedCombatModeSystem>().SetInCombatMode(owner, false);
        _entManager.RemoveComponent<NPCRangedCombatComponent>(owner);
        blackboard.Remove<EntityUid>(TargetKey);
        blackboard.Remove<TimeSpan>(TimerKey);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<NPCRangedCombatComponent>(owner, out var combat)
            || !blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager)
            || !_entManager.TryGetComponent<MobKeepDistanceComponent>(owner, out var keep))
            return HTNOperatorStatus.Failed;

        // The target can be deleted after the combat system last updated the status.
        if (!_entManager.EntityExists(target))
            return HTNOperatorStatus.Finished;

        combat.Target = target;
        if (_timing.CurTime >= blackboard.GetValueOrDefault<TimeSpan>(TimerKey, _entManager))
            return HTNOperatorStatus.Finished;

        if (_entManager.TryGetComponent<MobStateComponent>(target, out var state) && state.CurrentState > MobState.Alive
            || _combat.HasEmptyGun(owner))
            return HTNOperatorStatus.Finished;

        if (combat.Status != CombatStatus.Normal && combat.Status != CombatStatus.NotInSight)
            return HTNOperatorStatus.Failed;

        var distance = (_transform.GetWorldPosition(target) - _transform.GetWorldPosition(owner)).Length();
        if (distance <= keep.StandDistance)
        {
            keep.StandFarSince = TimeSpan.Zero;
            return HTNOperatorStatus.Continuing;
        }

        var now = _timing.CurTime;
        if (keep.StandFarSince == TimeSpan.Zero)
            keep.StandFarSince = now;

        return (now - keep.StandFarSince).TotalSeconds >= keep.StandLeave
            ? HTNOperatorStatus.Finished
            : HTNOperatorStatus.Continuing;
    }
}
