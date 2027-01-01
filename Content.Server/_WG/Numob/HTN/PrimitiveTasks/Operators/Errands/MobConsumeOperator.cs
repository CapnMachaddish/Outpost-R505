using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared.Nutrition.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>Eat or drink the held item until empty or interrupted.</summary>
[NumobRequires]
public sealed partial class MobConsumeOperator : MobOperator
{
    private const string UsesKey = "MobConsumeUses";
    private const string NextKey = "MobConsumeNext";

    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private SharedHandsSystem _hands = default!;
    private SharedInteractionSystem _interaction = default!;
    private SharedSolutionContainerSystem _solutions = default!;

    /// <summary>Blackboard key of the food or drink.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Time between bites or sips.</summary>
    [DataField]
    public TimeSpan Gap = TimeSpan.FromSeconds(3);

    /// <summary>Most bites or sips before the mob calls it finished.</summary>
    [DataField]
    public int MaxUses = 12;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _hands = sysManager.GetEntitySystem<SharedHandsSystem>();
        _interaction = sysManager.GetEntitySystem<SharedInteractionSystem>();
        _solutions = sysManager.GetEntitySystem<SharedSolutionContainerSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager) || _entManager.Deleted(item)
            || !_hands.IsHolding(owner, item, out _))
            return HTNOperatorStatus.Finished;

        var uses = blackboard.GetValueOrDefault<int>(UsesKey, _entManager);
        if (uses >= MaxUses || _entManager.System<TagSystem>().HasTag(item, "Trash"))
            return HTNOperatorStatus.Finished;

        if (_entManager.HasComponent<DrinkComponent>(item)
            && _solutions.TryGetDrainableSolution(item, out _, out var solution) && solution.Volume <= 0)
            return HTNOperatorStatus.Finished;

        var now = _timing.CurTime;
        if (blackboard.TryGetValue<TimeSpan>(NextKey, out var next, _entManager) && now < next)
            return HTNOperatorStatus.Continuing;

        // A bite or sip that doesn't happen won't on the next try either.
        if (!_interaction.UseInHandInteraction(owner, item))
        {
            blackboard.Remove<EntityUid>(Key);
            return HTNOperatorStatus.Finished;
        }

        blackboard.SetValue(NextKey, now + Gap);
        blackboard.SetValue(UsesKey, uses + 1);
        return HTNOperatorStatus.Continuing;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<int>(UsesKey);
        blackboard.Remove<TimeSpan>(NextKey);
    }
}
