using Content.Server._WG.RaceMoth;
using Content.Shared._WG.Cooking;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cooking;

public sealed partial class WGCookingSystem
{
    [Dependency] private WGClothCourseSystem _cloth = default!;

    /// <summary>
    /// What a recipe of ours makes of an item on a hearth: a <c>wgCookRecipe</c>, or a cloth course for a garment. A
    /// campfire asks <see cref="CookRecipe"/> alone, so it cooks no clothes.
    /// </summary>
    private (EntProtoId Result, float Seconds)? HearthRecipe(EntityUid item, WGCookMethod method)
    {
        if (CookRecipe(item, method) is { } recipe)
            return (recipe.Result, recipe.Seconds);

        if (_cloth.CourseFor(item) is { } course)
            return (course.Dish, course.Seconds);

        return null;
    }
}
