using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;

namespace Content.Shared.Chemistry.Reaction;

public sealed partial class ChemicalReactionSystem
{
    /// <summary>
    /// Adds the reactions the solution holds every reactant of to a set, made only if there are any. A water puddle or a
    /// body's blood is the first reactant of dozens of reactions and holds the rest of none, so most solutions need no set
    /// and ask no container for leave.
    /// </summary>
    private SortedSet<ReactionPrototype>? WGAddPossible(Solution solution, SortedSet<ReactionPrototype>? possible)
    {
        var contents = solution.Contents;
        for (var i = 0; i < contents.Count; i++)
        {
            var id = contents[i].Reagent.Prototype;
            if (WGListedBefore(solution, i) || !_reactionsSingle.TryGetValue(id, out var reactions))
                continue;

            foreach (var reaction in reactions)
            {
                if (WGHoldsReactants(solution, reaction))
                    (possible ??= new SortedSet<ReactionPrototype>()).Add(reaction);
            }
        }

        return possible;
    }

    /// <summary>Whether an earlier entry is the same reagent with other data, such as another person's blood.</summary>
    private static bool WGListedBefore(Solution solution, int index)
    {
        for (var i = 0; i < index; i++)
        {
            if (solution.Contents[i].Reagent.Prototype == solution.Contents[index].Reagent.Prototype)
                return true;
        }

        return false;
    }

    private static bool WGHoldsReactants(Solution solution, ReactionPrototype reaction)
    {
        foreach (var reactant in reaction.Reactants.Keys)
        {
            if (solution.GetTotalPrototypeQuantity(reactant) <= FixedPoint2.Zero)
                return false;
        }

        return true;
    }
}
