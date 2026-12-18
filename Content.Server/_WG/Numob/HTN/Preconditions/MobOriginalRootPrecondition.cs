using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.Preconditions;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>
/// Met for a mob whose root task before numob was one of the listed, so it keeps that task's own habits.
/// </summary>
[NumobRequires]
public sealed partial class MobOriginalRootPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;

    /// <summary>The root tasks whose mobs pass.</summary>
    [DataField(required: true)]
    public List<ProtoId<HTNCompoundPrototype>> Roots = new();

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<NumobComponent>(owner, out var ai) || ai.OriginalRoot is not { } root)
            return false;

        foreach (var listed in Roots)
        {
            if (listed.Id == root)
                return true;
        }

        return false;
    }
}
