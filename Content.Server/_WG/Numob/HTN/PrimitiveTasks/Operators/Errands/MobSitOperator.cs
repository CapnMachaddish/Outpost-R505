using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Interaction;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>Sit down until the plan ends.</summary>
[NumobRequires]
public sealed partial class MobSitOperator : MobOperator
{
    private const string SatKey = "MobSitSeat";

    [Dependency] private IEntityManager _entManager = default!;
    private SharedBuckleSystem _buckle = default!;
    private SharedInteractionSystem _interaction = default!;
    private SharedTransformSystem _transform = default!;

    /// <summary>Blackboard key of the seat.</summary>
    [DataField]
    public string Key = NumobBlackboard.Seat;

    /// <summary>How close, in tiles, the mob has to stand.</summary>
    [DataField]
    public float Reach = 1.5f;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _buckle = sysManager.GetEntitySystem<SharedBuckleSystem>();
        _interaction = sysManager.GetEntitySystem<SharedInteractionSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(Key, out var seat, _entManager)
            || !_entManager.TryGetComponent<StrapComponent>(seat, out var strap))
            return HTNOperatorStatus.Failed;

        if (_entManager.GetComponentOrNull<BuckleComponent>(owner)?.BuckledTo == seat)
        {
            blackboard.SetValue(SatKey, seat);
            return HTNOperatorStatus.Finished;
        }

        // Planned earlier: someone may have sat down since.
        if (strap.BuckledEntities.Count > 0 || !_interaction.InRangeUnobstructed(owner, seat, Reach))
            return HTNOperatorStatus.Failed;

        _transform.SetCoordinates(owner, _entManager.GetComponent<TransformComponent>(seat).Coordinates);
        if (!_buckle.TryBuckle(owner, owner, seat, popup: false))
            return HTNOperatorStatus.Failed;

        blackboard.SetValue(SatKey, seat);
        return HTNOperatorStatus.Finished;
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        if (!blackboard.TryGetValue<EntityUid>(SatKey, out var seat, _entManager))
            return;

        blackboard.Remove<EntityUid>(SatKey);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_entManager.GetComponentOrNull<BuckleComponent>(owner)?.BuckledTo == seat)
            _buckle.TryUnbuckle(owner, owner, popup: false);
    }
}
