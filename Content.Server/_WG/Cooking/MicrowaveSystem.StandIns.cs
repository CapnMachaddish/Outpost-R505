using Content.Server._WG.Cooking;
using Content.Server.Nutrition.Components;

namespace Content.Server.Kitchen.EntitySystems;

public sealed partial class MicrowaveSystem
{
    [Dependency] private WGCookingSystem _wgCooking = default!;

    /// <summary>What went into the portion being made, as far as stand-ins go.</summary>
    private readonly List<(string? Proto, WGStandInComponent? Stand)> _wgUsed = new();

    /// <summary>
    /// What an item counts as in a recipe: the ingredient a food stands in for, as a caught fish's fillet does for carp,
    /// else its own prototype.
    /// </summary>
    private string WgIngredient(EntityUid item, string id)
    {
        return HasComp<FoodComponent>(item) && TryComp<WGStandInComponent>(item, out var stand) && stand.For.Count > 0
            ? stand.For[0].Id
            : id;
    }
}
