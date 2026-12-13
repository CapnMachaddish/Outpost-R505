using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cooking;

/// <summary>What a cook must hold to work at the board: the server checks it, and the window says so before a round is played.</summary>
public static class WGBoardTools
{
    /// <summary>The tool quality a rolling pin has, and that a rolling step asks for.</summary>
    public const string Rolling = "Rolling";

    /// <summary>The tag of anything that cuts on the board.</summary>
    public static readonly ProtoId<TagPrototype> Knife = "Knife";
}

[Serializable, NetSerializable]
public enum WGPrepBoardUiKey : byte
{
    Key,
}

/// <summary>The prep board window: what lies on the board, and the dishes it could make.</summary>
[Serializable, NetSerializable]
public sealed class WGPrepBoardState(List<WGPrepItemView> items, List<WGPrepRecipeView> recipes) : BoundUserInterfaceState
{
    public readonly List<WGPrepItemView> Items = items;
    public readonly List<WGPrepRecipeView> Recipes = recipes;
}

/// <summary>Work done on something on the board by hand, each with its own minigame.</summary>
[Serializable, NetSerializable]
public enum WGBoardWork : byte
{
    /// <summary>Dough, pushed and folded.</summary>
    Knead,

    /// <summary>Dough rolled out flat with a rolling pin, into what its rolling makes.</summary>
    Roll,

    /// <summary>A batter, whisked smooth.</summary>
    Whisk,
}

/// <summary>An item on the board, with its cut options and the cuts each takes.</summary>
/// <param name="Works">The work it can still be given by hand.</param>
/// <param name="Fillet">Whether its first cut is a fillet, traced along a curve and not chopped straight.</param>
[Serializable, NetSerializable]
public sealed record WGPrepItemView(NetEntity Entity, string Name, string? Prototype, int Cuts, List<string> Options, List<int> OptionCuts,
    List<WGBoardWork>? Works = null, bool Fillet = false);

/// <summary>A dish the board's contents are working toward: what is there and what is still missing.</summary>
/// <param name="Recipe">The recipe's id, to ask for that dish by.</param>
/// <param name="Kitchen">Whether it is a kitchen recipe, not one of the board's own.</param>
[Serializable, NetSerializable]
public sealed record WGPrepRecipeView(string Name, string? Result, List<string> Have, List<string> Missing, bool Unbaked, string Recipe = "", bool Kitchen = false);

/// <summary>Puts the board's contents together into the first dish they make, or into the one recipe picked.</summary>
[Serializable, NetSerializable]
public sealed class WGPrepBoardAssembleMessage(string? recipe = null, bool kitchen = false) : BoundUserInterfaceMessage
{
    public readonly string? Recipe = recipe;
    public readonly bool Kitchen = kitchen;
}

/// <summary>Takes one thing off the board into the hand.</summary>
[Serializable, NetSerializable]
public sealed class WGPrepBoardTakeMessage(NetEntity item) : BoundUserInterfaceMessage
{
    public readonly NetEntity Item = item;
}

/// <summary>A round of kneading, rolling or whisking, scored 0 to 1.</summary>
[Serializable, NetSerializable]
public sealed class WGPrepBoardWorkMessage(NetEntity item, WGBoardWork work, float score) : BoundUserInterfaceMessage
{
    public readonly NetEntity Item = item;
    public readonly WGBoardWork Work = work;
    public readonly float Score = score;
}

/// <summary>A finished chop, scored 0 to 1.</summary>
[Serializable, NetSerializable]
public sealed class WGPrepBoardChopMessage(NetEntity item, float score, int option = 0) : BoundUserInterfaceMessage
{
    public readonly NetEntity Item = item;
    public readonly float Score = score;

    /// <summary>Which way of cutting it, of the item's <see cref="WGPrepItemView.Options"/>.</summary>
    public readonly int Option = option;
}
