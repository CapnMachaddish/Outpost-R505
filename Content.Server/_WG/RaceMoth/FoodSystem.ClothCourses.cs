using Content.Server._WG.RaceMoth;

namespace Content.Server.Nutrition.EntitySystems;

public sealed partial class FoodSystem
{
    [Dependency] private WGClothCourseSystem _wgCloth = default!;

    /// <summary>Says so and returns true if a garment has something in it, which whoever eats it would swallow as well.</summary>
    private bool WgPocketsFull(EntityUid food, EntityUid user)
    {
        if (!_wgCloth.PocketsFull(food))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-cloth-course-full", ("item", food)), user, user);
        return true;
    }
}
