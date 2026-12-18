using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Matches a mob currently using at least one of the listed traits.</summary>
[NumobRequires(typeof(NumobComponent))]
public sealed partial class MobTraitPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entities = default!;

    /// <summary>Any of these traits enables this branch.</summary>
    [DataField(required: true)]
    public List<string> Traits = new();

    public override bool IsMet(NPCBlackboard blackboard)
    {
        if (!_entities.TryGetComponent<NumobComponent>(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), out var ai))
            return false;

        foreach (var active in ai.ActiveTraits)
        {
            if (Traits.Contains(active.Id))
                return true;
        }

        return false;
    }
}
