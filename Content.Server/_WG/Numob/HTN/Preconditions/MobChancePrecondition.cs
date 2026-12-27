using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Rolls once per planning check.</summary>
[NumobRequires]
public sealed partial class MobChancePrecondition : HTNPrecondition
{
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>Chance from 0 to 1 that the check passes.</summary>
    [DataField(required: true)]
    public float Chance;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _random.Prob(Math.Clamp(Chance, 0f, 1f));
    }
}
