using System.Linq;
using Content.Shared._WG.Cooking;

namespace Content.Server._WG.Cooking;

/// <summary>Raised on whoever finished a home-cooked dish, after its buff was given.</summary>
[ByRefEvent]
public readonly record struct WGDishFinishedEvent(EntityUid Eater, IReadOnlyList<WGMealTrait> Traits, float Minutes);

public sealed partial class WGMealSystem
{
    /// <summary>
    /// Has a meal buff last at least until <paramref name="until"/>, if it is still the one with these traits. Never
    /// shortens it, and doing it twice adds nothing.
    /// </summary>
    public bool Prolong(EntityUid uid, IReadOnlyList<WGMealTrait> traits, TimeSpan until)
    {
        if (_mobs.IsDead(uid) || !TryComp<WGWellFedComponent>(uid, out var fed) || !fed.Traits.SequenceEqual(traits.Take(3)) || fed.Until >= until)
            return false;

        fed.Until = until;
        return true;
    }

    /// <summary>Gives the comfort of a shared meal, unless they had it a moment ago.</summary>
    public void ShareMeal(EntityUid uid)
    {
        var now = _timing.CurTime;
        if (_mobs.IsDead(uid) || TryComp<WGComfortComponent>(uid, out var comfort) && SharedLately(comfort, now))
            return;

        AddComfort(uid, SharedMealComfort);
        if (!TryComp(uid, out comfort))
            return;

        comfort.LastShared = now;
        _popup.PopupEntity(Loc.GetString("wg-comfort-shared"), uid, uid);
    }
}
