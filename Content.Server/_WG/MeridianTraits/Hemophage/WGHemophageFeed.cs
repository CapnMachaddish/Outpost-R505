using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.MeridianTraits.Hemophage;

/// <summary>
/// Feeds the reagent being metabolised to a hemophage as its blood meal, infused, scaled as ModifyBloodLevel is. For a
/// blood such as universal globin, which a hemophage takes as a meal rather than as its own blood. Does nothing for
/// anyone else.
/// </summary>
[UsedImplicitly]
public sealed partial class WGHemophageFeed : EntityEffect
{
    /// <summary>Units fed in a full metabolism tick.</summary>
    [DataField]
    public FixedPoint2 Amount = 1.0f;

    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("wg-reagent-effect-guidebook-hemophage-feed", ("chance", Probability));

    public override void Effect(EntityEffectBaseArgs args)
    {
        if (args is not EntityEffectReagentArgs { Reagent: { } reagent } reagentArgs)
            return;

        args.EntityManager.System<WGHemophageSystem>()
            .TryGiveBlood(args.TargetEntity, Amount * reagentArgs.Scale, reagent.ID);
    }
}
