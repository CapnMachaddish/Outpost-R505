using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Allergies;

/// <summary>Passes unless the body digests this reagent safely (<see cref="WGReagentToleranceComponent"/>).</summary>
[UsedImplicitly]
public sealed partial class WGNotTolerated : EntityEffectCondition
{
    [DataField(required: true)]
    public ProtoId<ReagentPrototype> Reagent;

    public override bool Condition(EntityEffectBaseArgs args)
    {
        return !args.EntityManager.TryGetComponent(args.TargetEntity, out WGReagentToleranceComponent? tolerance) ||
               !tolerance.Reagents.Contains(Reagent);
    }

    public override string GuidebookExplanation(IPrototypeManager prototype)
    {
        return Loc.GetString("wg-reagent-effect-condition-guidebook-not-tolerated",
            ("name", prototype.Index(Reagent).LocalizedName));
    }
}
