using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>Use a held item on the target.</summary>
[NumobRequires]
public sealed partial class MobUseOnOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobErrandSystem _errands = default!;
    private SharedHandsSystem _hands = default!;
    private SharedInteractionSystem _interaction = default!;

    /// <summary>Blackboard key of the held thing to use.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key of what the thing is used on.</summary>
    [DataField]
    public string TargetKey = NumobBlackboard.ErrandTarget;

    /// <summary>How close, in tiles, the mob has to stand.</summary>
    [DataField]
    public float Reach = 1.5f;

    /// <summary>With nothing to use the task counts as done, not failed.</summary>
    [DataField]
    public bool Optional;

    /// <summary>
    /// Above zero, a thing still in hand afterwards is dropped and left alone by every mob for this long: the target
    /// wouldn't take it.
    /// </summary>
    [DataField]
    public TimeSpan Reject;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _errands = sysManager.GetEntitySystem<MobErrandSystem>();
        _hands = sysManager.GetEntitySystem<SharedHandsSystem>();
        _interaction = sysManager.GetEntitySystem<SharedInteractionSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (Held(owner, blackboard) is not { } item)
            return Optional ? HTNOperatorStatus.Finished : HTNOperatorStatus.Failed;

        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager) || _entManager.Deleted(target)
            || !_interaction.InRangeUnobstructed(owner, target, Reach))
            return HTNOperatorStatus.Failed;

        var coordinates = _entManager.GetComponent<TransformComponent>(target).Coordinates;
        _interaction.InteractUsing(owner, item, target, coordinates);
        if (Reject > TimeSpan.Zero && !_entManager.Deleted(item) && _hands.IsHolding(owner, item, out _))
        {
            _hands.TryDrop(owner, item);
            _errands.Reject(item, Reject);
        }

        return HTNOperatorStatus.Finished;
    }

    private EntityUid? Held(EntityUid owner, NPCBlackboard blackboard)
    {
        if (blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager) && !_entManager.Deleted(item)
            && _hands.IsHolding(owner, item, out _))
            return item;

        return null;
    }
}
