using Content.Shared.EntityEffects;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Moyo;

/// <summary>
/// A reagent a Moyo's chem stream metabolises goes to its blood: deep-blue a unit for each unit taken in, copper a
/// set <see cref="Amount"/> a tick.
/// </summary>
public sealed partial class WGMoyoDeepBlueRefill : EntityEffect
{
    /// <summary>Units of deep-blue a full tick gives, scaled as ModifyBloodLevel is. Unset: a unit for each unit metabolised.</summary>
    [DataField]
    public float? Amount;

    public override void Effect(EntityEffectBaseArgs args)
    {
        if (args is not EntityEffectReagentArgs reagent)
            return;

        // Copper only helps a living body rebuild its own; deep-blue taken in fills a dead one too.
        if (Amount != null && args.EntityManager.System<MobStateSystem>().IsDead(args.TargetEntity))
            return;

        var units = Amount is { } tick ? tick * reagent.Scale.Float() : reagent.Quantity.Float();
        args.EntityManager.System<WGMoyoDeepBlueSystem>().Refill(args.TargetEntity, units);
    }

    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) =>
        Loc.GetString(Amount == null
                ? "reagent-effect-guidebook-wg-moyo-deep-blue-refill"
                : "reagent-effect-guidebook-wg-moyo-deep-blue-rebuild",
            ("chance", Probability));
}
