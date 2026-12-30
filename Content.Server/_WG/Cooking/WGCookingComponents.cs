using Content.Shared._WG.Cooking;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Item;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cooking;

/// <summary>A hearth stove: a hob that holds one pan or pot over the fire, and an oven that bakes what is put in it.</summary>
[RegisterComponent, Access(typeof(WGCookingSystem))]
public sealed partial class WGHearthComponent : Component
{
    public const string Hob = "wg-hob";
    public const string Oven = "wg-oven";

    /// <summary>Whether it has a hob for a pan or pot; a converted microwave has only its oven.</summary>
    [DataField("hob")]
    public bool HasHob = true;

    /// <summary>How many things the oven holds; 0 for no oven.</summary>
    [DataField]
    public int OvenCapacity = 4;

    /// <summary>Seconds of heat a second gives; a hotter hearth cooks faster.</summary>
    [DataField]
    public float Heat = 1f;

    /// <summary>Whether it must be anchored to burn; a folding camp stove only needs to sit on the ground.</summary>
    [DataField]
    public bool NeedsAnchor = true;

    /// <summary>Whether it still microwaves an artifact used on it, which no oven takes.</summary>
    [DataField]
    public bool Microwaves;

    [ViewVariables]
    public float SizzleTimer;

    /// <summary>When the oven was last tended; a tending counts once every <see cref="WGCookingSystem.TendEvery"/>.</summary>
    [ViewVariables]
    public TimeSpan? LastTend;
}

/// <summary>Cookware that stands in for kitchen ware a recipe asks for, as a wooden bowl does for the kitchen's bowl.</summary>
[RegisterComponent, Access(typeof(WGCookingSystem))]
public sealed partial class WGStandInComponent : Component
{
    [DataField(required: true)]
    public List<EntProtoId> For = new();

    /// <summary>Reagents the real thing brings to a dish that this one doesn't, as carp's toxin to other fish.</summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> Without = new();
}

/// <summary>An unbaked kitchen recipe (<c>microwaveMealRecipe</c>) waiting to be cooked.</summary>
[RegisterComponent, Access(typeof(WGCookingSystem))]
public sealed partial class WGRawDishComponent : Component
{
    [DataField]
    public string Recipe = string.Empty;

    /// <summary>Reagents the baked dish leaves out, for what stood in when it was put together.</summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> Without = new();
}

/// <summary>A frying pan: holds a few things to fry when it sits on a lit hob.</summary>
[RegisterComponent, Access(typeof(WGCookingSystem))]
public sealed partial class WGPanComponent : Component
{
    public const string Contents = "wg-pan";

    [DataField]
    public int Capacity = 3;

    /// <summary>When it was last flipped; a round of flipping counts once every <see cref="WGCookingSystem.FlipEvery"/>.</summary>
    [ViewVariables]
    public TimeSpan? LastFlip;
}

/// <summary>A cooking pot: water in it boils on a lit hob, and stew ingredients added to boiling water become soup.</summary>
[RegisterComponent, Access(typeof(WGCookingSystem))]
public sealed partial class WGPotComponent : Component
{
    [DataField]
    public string Solution = "pot";

    /// <summary>A kettle: it brews drinks (<c>wgBrewRecipe</c>) and makes no soup; a pot makes soup and brews nothing.</summary>
    [DataField]
    public bool Kettle;

    /// <summary>Seconds of heat the water has had; it boils at <see cref="BoilAt"/> and cools off the hob.</summary>
    [DataField]
    public float Boil;

    [DataField]
    public float BoilAt = 20f;

    /// <summary>Water each ingredient turns into soup.</summary>
    [DataField]
    public float Portion = 30f;

    [DataField]
    public List<WGStewJob> Jobs = new();

    /// <summary>How well it has been stirred since the last portion came out; 1 or more makes that portion bigger.</summary>
    [ViewVariables]
    public float Stirred;

    /// <summary>When it was last stirred; a stir counts once every <see cref="WGCookingSystem.StirEvery"/>.</summary>
    [ViewVariables]
    public TimeSpan? LastStir;
}

/// <summary>An ingredient, or a combined set of them, stewing in a pot; saved with the pot.</summary>
[DataDefinition]
public sealed partial class WGStewJob
{
    [DataField]
    public string Recipe = string.Empty;

    [DataField]
    public float Left;

    /// <summary>The prototype that went in, for combining; empty once combined.</summary>
    /// <remarks>With an empty <see cref="Recipe"/>, it makes no soup alone and waits for the rest of a stew of several.</remarks>
    [DataField]
    public string Ingredient = string.Empty;

    /// <summary>The combining tags the ingredient carried.</summary>
    [DataField]
    public HashSet<string> Tags = new();

    /// <summary>Portions of water it turns into soup.</summary>
    [DataField]
    public int Portions = 1;

    /// <summary>Quality steps of what went in; a kettle brews a quarter more for each.</summary>
    [DataField]
    public int Quality;
}

/// <summary>A prep board: ingredients laid on it come together into a raw dish when they make one.</summary>
[RegisterComponent, Access(typeof(WGCookingSystem))]
public sealed partial class WGPrepBoardComponent : Component
{
    public const string Contents = "wg-board";

    /// <summary>Room for the biggest kitchen recipes, such as a crazy hamburger, with a jug of anything they need.</summary>
    [DataField]
    public int Capacity = 12;

    /// <summary>The largest item it takes, for a board small enough to carry; null for any.</summary>
    [DataField]
    public ProtoId<ItemSizePrototype>? MaxItemSize;
}

/// <summary>Heat an item has taken in a pan or an oven; added as it cooks.</summary>
[RegisterComponent, Access(typeof(WGCookingSystem))]
public sealed partial class WGHeatingComponent : Component
{
    [DataField]
    public float Heat;

    /// <summary>It is a finished dish, so more heat only burns it.</summary>
    [DataField]
    public bool Done;

    [DataField]
    public bool Smoking;
}

/// <summary>
/// The care that has gone into something so far: kneading, rolling, whisking, a tended oven, a flipped pan. With
/// enough of it, what it becomes comes out a grade finer.
/// </summary>
[RegisterComponent, Access(typeof(WGCookingSystem))]
public sealed partial class WGCareComponent : Component
{
    [DataField]
    public float Care;

    /// <summary>The work already done on it by hand; each kind counts once.</summary>
    [DataField]
    public HashSet<WGBoardWork> Worked = new();
}

/// <summary>
/// Marks what a cook with no hands on the board (the crew's chef) put in an oven, through baking, so he takes out his
/// own dish and leaves what others slid in beside it. Once baked it keeps in the oven until he does.
/// </summary>
[RegisterComponent, Access(typeof(WGCookingSystem))]
public sealed partial class WGBakedForComponent : Component
{
    [ViewVariables]
    public EntityUid Cook;
}
