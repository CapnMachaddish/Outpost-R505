using System.Linq;
using Content.Shared._WG.Cooking;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;

namespace Content.Server._WG.Cooking;

/// <summary>A pepper mill: used on a home-cooked dish, it grinds what it holds over it in a minigame.</summary>
[RegisterComponent, Access(typeof(WGMealSystem))]
public sealed partial class WGMillComponent : Component
{
    /// <summary>The dish it is being ground over.</summary>
    [ViewVariables]
    public EntityUid? Dish;

    /// <summary>Who is grinding; the score counts from them alone.</summary>
    [ViewVariables]
    public EntityUid? User;
}

/// <summary>A serving platter: a home-cooked dish used on it is plated in a minigame.</summary>
[RegisterComponent, Access(typeof(WGMealSystem))]
public sealed partial class WGPlatterComponent : Component
{
    /// <summary>The dish being laid out on it.</summary>
    [ViewVariables]
    public EntityUid? Dish;

    /// <summary>Who is plating; the score counts from them alone.</summary>
    [ViewVariables]
    public EntityUid? User;
}

/// <summary>The finishing touches: freshly ground seasoning from a mill, and plating on a platter.</summary>
public sealed partial class WGMealSystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    /// <summary>Comfort a perfectly plated dish gives whoever eats it, on top of the meal's own.</summary>
    private const float PlatedComfort = 12f;

    private void InitializeGarnish()
    {
        SubscribeLocalEvent<WGMillComponent, WGMillGrindMessage>(OnGrind);
        SubscribeLocalEvent<WGPlatterComponent, InteractUsingEvent>(OnPlatterUsing);
        SubscribeLocalEvent<WGPlatterComponent, WGPlatterPlateMessage>(OnPlate);
    }

    /// <summary>
    /// Whether someone else is at a mill's or platter's minigame. It holds one dish at a time, so a second cook waits
    /// and the first one's score can't land on the second one's dish.
    /// </summary>
    private bool Busy(EntityUid tool, Enum key, EntityUid user)
    {
        if (!_ui.GetActors(tool, key).Any(actor => actor != user))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-garnish-busy", ("item", tool)), tool, user);
        return true;
    }

    /// <summary>Whether a dish has room for a seasoning it doesn't carry yet; says why not.</summary>
    private bool CanSeason(Entity<WGMealComponent> dish, WGSeasoningPrototype seasoning, EntityUid user)
    {
        if (dish.Comp.Seasonings.Contains(seasoning.ID))
        {
            _popup.PopupEntity(Loc.GetString("wg-season-already", ("seasoning", Loc.GetString(seasoning.Name))), dish, user);
            return false;
        }

        if (dish.Comp.Seasonings.Count < MaxSeasonings)
            return true;

        _popup.PopupEntity(Loc.GetString("wg-season-full"), dish, user);
        return false;
    }

    /// <summary>Opens the mill's grinding minigame over a dish, if the mill holds a seasoning the dish can take.</summary>
    private bool TryStartGrinding(Entity<WGMillComponent> mill, Entity<WGMealComponent> dish, EntityUid user)
    {
        if (SeasoningFor(mill) is not { } seasoning)
        {
            _popup.PopupEntity(Loc.GetString("wg-mill-empty"), mill, user);
            return true;
        }

        if (!CanSeason(dish, seasoning, user) || Busy(mill, WGMillUiKey.Key, user))
            return true;

        mill.Comp.Dish = dish;
        mill.Comp.User = user;
        _ui.SetUiState(mill.Owner, WGMillUiKey.Key, new WGGarnishState(Name(dish), MetaData(dish).EntityPrototype?.ID));
        _ui.OpenUi(mill.Owner, WGMillUiKey.Key, user);
        return true;
    }

    private void OnGrind(Entity<WGMillComponent> ent, ref WGMillGrindMessage args)
    {
        _ui.CloseUi(ent.Owner, WGMillUiKey.Key, args.Actor);
        if (ent.Comp.User != args.Actor || ent.Comp.Dish is not { } dish || !TryComp<WGMealComponent>(dish, out var meal)
            || !_interaction.InRangeUnobstructed(args.Actor, dish) || SeasoningFor(ent) is not { } seasoning)
            return;

        ent.Comp.Dish = null;
        ent.Comp.User = null;
        Season((dish, meal), seasoning, ent, args.Actor, WGCookingSystem.Score(args.Score));
    }

    private void OnPlatterUsing(Entity<WGPlatterComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<WGMealComponent>(args.Used, out var meal))
            return;

        args.Handled = true;
        StartPlating(ent, (args.Used, meal), args.User);
    }

    /// <summary>Opens the platter's plating minigame over a dish that hasn't been plated yet.</summary>
    private void StartPlating(Entity<WGPlatterComponent> platter, Entity<WGMealComponent> dish, EntityUid user)
    {
        if (dish.Comp.Plated > 0f)
        {
            _popup.PopupEntity(Loc.GetString("wg-plate-already"), dish, user);
            return;
        }

        if (Busy(platter, WGPlatterUiKey.Key, user))
            return;

        platter.Comp.Dish = dish;
        platter.Comp.User = user;
        _ui.SetUiState(platter.Owner, WGPlatterUiKey.Key, new WGGarnishState(Name(dish), MetaData(dish).EntityPrototype?.ID));
        _ui.OpenUi(platter.Owner, WGPlatterUiKey.Key, user);
    }

    private void OnPlate(Entity<WGPlatterComponent> ent, ref WGPlatterPlateMessage args)
    {
        _ui.CloseUi(ent.Owner, WGPlatterUiKey.Key, args.Actor);
        if (ent.Comp.User != args.Actor || ent.Comp.Dish is not { } dish || !TryComp<WGMealComponent>(dish, out var meal)
            || meal.Plated > 0f || !_interaction.InRangeUnobstructed(args.Actor, dish))
            return;

        ent.Comp.Dish = null;
        ent.Comp.User = null;
        Plate((dish, meal), args.Actor, args.Score);
    }

    /// <summary>Plates a dish as the minigame scored it: eaten, it gives that much more comfort.</summary>
    public void Plate(Entity<WGMealComponent> dish, EntityUid user, float score)
    {
        score = WGCookingSystem.Score(score);
        // Even a clumsy plate is a plate; it can't be laid out again.
        dish.Comp.Plated = Math.Max(0.1f, score);
        _popup.PopupEntity(Loc.GetString(score >= 0.75f ? "wg-plate-good" : score >= 0.4f ? "wg-plate-fair" : "wg-plate-poor", ("dish", dish.Owner)),
            dish, user);
    }

    private void ExaminePlated(Entity<WGMealComponent> ent, ExaminedEvent args)
    {
        if (ent.Comp.Plated >= 0.75f)
            args.PushMarkup(Loc.GetString("wg-plate-examine-good"));
        else if (ent.Comp.Plated > 0f)
            args.PushMarkup(Loc.GetString("wg-plate-examine"));
    }
}
