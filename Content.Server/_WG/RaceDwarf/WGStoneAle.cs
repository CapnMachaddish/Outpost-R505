using System.Linq;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Shared._WG.Cooking;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDwarf;

/// <summary>
/// What stone ale does for a dwarf: a buff in the slot hot drinks use, at a tea's strength, and drunkenness that lasts just
/// as long.
/// </summary>
public sealed partial class WGStoneAle : EntityEffect
{
    [DataField(required: true)]
    public List<WGMealTrait> Traits = new();

    [DataField]
    public float Strength = 0.8f;

    /// <summary>How long the buff and the drunkenness last after the last sip.</summary>
    [DataField]
    public float Minutes = 3f;

    [DataField]
    public float Comfort = 0.3f;

    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        var traits = string.Join(", ", Traits.Select(trait => Loc.GetString("wg-meal-trait-" + trait.ToString().ToLowerInvariant())));
        return Loc.GetString("reagent-effect-guidebook-wg-stone-ale", ("traits", traits));
    }

    public override void Effect(EntityEffectBaseArgs args)
    {
        var ev = new WGMealBuffEvent(args.TargetEntity, Traits, Strength, Minutes, true, Comfort);
        args.EntityManager.EventBus.RaiseEvent(EventSource.Local, ref ev);
        args.EntityManager.System<WGAlcoholSystem>().HoldDrunkenness(args.TargetEntity, Minutes * 60f, true);
    }
}
