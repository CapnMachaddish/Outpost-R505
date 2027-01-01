using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.MeridianTraits.Hemophage;

/// <summary>Passes when the target is, or with <see cref="Hemophage"/> false is not, a hemophage.</summary>
public sealed partial class WGHemophage : EntityEffectCondition
{
    /// <summary>Whether the condition passes for a hemophage, or for anyone else.</summary>
    [DataField]
    public bool Hemophage = true;

    public override bool Condition(EntityEffectBaseArgs args)
    {
        return args.EntityManager.HasComponent<WGHemophageComponent>(args.TargetEntity) == Hemophage;
    }

    public override string GuidebookExplanation(IPrototypeManager prototype)
    {
        return Loc.GetString("wg-reagent-effect-condition-guidebook-hemophage", ("hemophage", Hemophage));
    }
}
