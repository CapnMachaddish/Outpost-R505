using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BloodChemistry.EntityEffects;

/// <summary>
/// Destroys blood in the target's bloodstream without spilling it, scaled as ModifyBloodLevel is: clots the body breaks
/// down rather than bleeds.
/// </summary>
[UsedImplicitly]
public sealed partial class WGDestroyBlood : EntityEffect
{
    /// <summary>Units destroyed in a full metabolism tick.</summary>
    [DataField]
    public FixedPoint2 Amount = 1.0f;

    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("reagent-effect-guidebook-modify-blood-level", ("chance", Probability), ("deltasign", -1));

    public override void Effect(EntityEffectBaseArgs args)
    {
        var amount = Amount;
        if (args is EntityEffectReagentArgs reagentArgs)
            amount *= reagentArgs.Scale;

        args.EntityManager.System<WGBloodChemistrySystem>().DestroyBlood(args.TargetEntity, amount);
    }
}
