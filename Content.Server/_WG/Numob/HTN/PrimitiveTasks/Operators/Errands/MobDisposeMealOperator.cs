using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.Components;
using Content.Shared.Tag;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>Dispose of a wrapper or the empty drink from this meal, even if the bin has gone.</summary>
[NumobRequires]
public sealed partial class MobDisposeMealOperator : MobOperator
{
    [Dependency] private IEntityManager _entities = default!;

    /// <summary>Use the selected bin when available.</summary>
    [DataField]
    public bool Bin = true;

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var hands = _entities.System<SharedHandsSystem>();
        if (!blackboard.TryGetValue<EntityUid>(NumobBlackboard.Meal, out var item, _entities))
            return HTNOperatorStatus.Finished;

        blackboard.Remove<EntityUid>(NumobBlackboard.Meal);
        if (_entities.Deleted(item) || !hands.IsHolding(owner, item, out _))
            return HTNOperatorStatus.Finished;

        var empty = _entities.HasComponent<DrinkComponent>(item)
            && _entities.System<SharedSolutionContainerSystem>().TryGetDrainableSolution(item, out _, out var solution)
            && solution.Volume <= 0;
        if (!empty && !_entities.System<TagSystem>().HasTag(item, "Trash"))
            return HTNOperatorStatus.Finished;

        var interaction = _entities.System<SharedInteractionSystem>();
        if (Bin && blackboard.TryGetValue<EntityUid>(NumobBlackboard.Place, out var bin, _entities)
            && !_entities.Deleted(bin) && interaction.InRangeUnobstructed(owner, bin, 1.5f))
            interaction.InteractUsing(owner, item, bin, _entities.GetComponent<TransformComponent>(bin).Coordinates);

        if (!_entities.Deleted(item) && hands.IsHolding(owner, item, out _))
        {
            hands.TryDrop(owner, item);
            _entities.System<MobErrandSystem>().Reject(item, TimeSpan.FromMinutes(1));
        }

        return HTNOperatorStatus.Finished;
    }
}
