using Content.Shared.EntityEffects;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Chimera;

/// <summary>
/// Passes unless the target is a medical bounty patient or a body still on its
/// <see cref="ChimeraTurnCooldownComponent"/> cooldown.
/// </summary>
[UsedImplicitly]
public sealed partial class ChimeraTurnReady : EntityEffectCondition
{
    public override bool Condition(EntityEffectBaseArgs args)
    {
        return args.EntityManager.System<DropOriginalBodyOnDeathSystem>().CanTurn(args.TargetEntity);
    }

    public override string GuidebookExplanation(IPrototypeManager prototype)
    {
        return Loc.GetString("wg-reagent-effect-condition-guidebook-chimera-turn-ready");
    }
}
