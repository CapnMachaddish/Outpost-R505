using Content.Server._WG.Cooking;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Random;
using Content.Shared.Random.Helpers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.RaceGoblin.BinStew;

/// <summary>
/// Goblin stew: which rubbish a pot takes, and what it tastes of. The recipe and the reagent are in bin_stew.yml. The pot
/// makes the stew from its water alone, so nothing that was in the rubbish comes through.
/// </summary>
public sealed partial class WGBinStewSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private WGScrapSystem _scraps = default!;

    /// <summary>The stew's own flavour, which stands for whichever it has this time.</summary>
    private const string Marker = "WGBinStew";

    private static readonly ProtoId<WeightedRandomPrototype> Flavours = "WGBinStewFlavours";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStewIngredientEvent>(OnIngredient);
        SubscribeLocalEvent<FlavorProfileModificationEvent>(OnFlavours);
    }

    /// <summary>
    /// Only real rubbish goes in, and only empty. A match is for the fire and a cup or a bottle for ladling, whatever tag
    /// they have.
    /// </summary>
    private void OnIngredient(ref WGStewIngredientEvent ev)
    {
        if (!_scraps.HasTrashTag(ev.Item))
            return;

        if (!_scraps.IsRubbish(ev.Item) || HasComp<SolutionTransferComponent>(ev.Item))
        {
            ev.Cancelled = true;
            return;
        }

        ev.Reason = _scraps.Refusal(ev.Item);
        ev.Cancelled = ev.Reason != null;
    }

    private void OnFlavours(FlavorProfileModificationEvent ev)
    {
        if (ev.Flavors.Remove(Marker))
            ev.Flavors.Add(_prototypes.Index(Flavours).Pick(_random));
    }
}
