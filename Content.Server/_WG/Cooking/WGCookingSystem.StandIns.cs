using System.Linq;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cooking;

/// <summary>What a dish made with stand-ins leaves out.</summary>
public sealed partial class WGCookingSystem
{
    /// <summary>An ingredient as far as stand-ins go, which outlasts the item itself.</summary>
    public (string? Proto, WGStandInComponent? Stand) Ingredient(EntityUid item)
    {
        return (MetaData(item).EntityPrototype?.ID, CompOrNull<WGStandInComponent>(item));
    }

    /// <summary>
    /// The reagents a dish of these ingredients leaves out of its recipe's: what a stand-in among them doesn't bring,
    /// unless the real thing it stands in for went in too.
    /// </summary>
    public List<ProtoId<ReagentPrototype>> Withheld(IReadOnlyCollection<(string? Proto, WGStandInComponent? Stand)> used)
    {
        var without = new HashSet<ProtoId<ReagentPrototype>>();
        foreach (var (_, stand) in used)
        {
            if (stand == null || used.Any(other => stand.For.Any(f => f.Id == other.Proto)))
                continue;
            without.UnionWith(stand.Without);
        }

        return without.ToList();
    }

    private List<ProtoId<ReagentPrototype>> Withheld(IEnumerable<EntityUid> ingredients)
    {
        return Withheld(ingredients.Select(Ingredient).ToList());
    }

    /// <summary>Takes those reagents out of a dish just made.</summary>
    public void Withhold(EntityUid dish, List<ProtoId<ReagentPrototype>> without)
    {
        if (without.Count == 0 || !TryComp<SolutionContainerManagerComponent>(dish, out var manager))
            return;

        foreach (var (_, soln) in _solutions.EnumerateSolutions((dish, manager)))
        {
            foreach (var reagent in without)
            {
                var held = soln.Comp.Solution.GetTotalPrototypeQuantity(reagent.Id);
                if (held > FixedPoint2.Zero)
                    _solutions.RemoveReagent(soln, reagent.Id, held);
            }
        }
    }
}
