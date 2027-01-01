using Content.Shared.EntityEffects;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BloodChemistry.EntityEffects;

/// <summary>
/// Passes when the reagent being metabolised is, or with <see cref="Restores"/> false is not, one of the restoration
/// chemicals of the target body's blood chemistry. A non-reagent effect counts as not restoring.
/// </summary>
[UsedImplicitly]
public sealed partial class WGRestoresBlood : EntityEffectCondition
{
    /// <summary>Whether the condition passes when the reagent restores the target's blood, or when it doesn't.</summary>
    [DataField]
    public bool Restores = true;

    public override bool Condition(EntityEffectBaseArgs args)
    {
        if (args is not EntityEffectReagentArgs { Reagent: { } reagent })
            return !Restores;

        return args.EntityManager.System<WGBloodChemistrySystem>().Restores(args.TargetEntity, reagent.ID) == Restores;
    }

    public override string GuidebookExplanation(IPrototypeManager prototype)
    {
        return Loc.GetString("wg-reagent-effect-condition-guidebook-restores-blood", ("restores", Restores));
    }
}
