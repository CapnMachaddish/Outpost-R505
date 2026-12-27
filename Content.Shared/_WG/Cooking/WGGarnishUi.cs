using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cooking;

[Serializable, NetSerializable]
public enum WGMillUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum WGPlatterUiKey : byte
{
    Key,
}

/// <summary>What a pepper mill is grinding over, or a platter is being laid with, for its minigame to draw.</summary>
[Serializable, NetSerializable]
public sealed class WGGarnishState(string dish, string? prototype) : BoundUserInterfaceState
{
    public readonly string Dish = dish;
    public readonly string? Prototype = prototype;
}

/// <summary>The grinding minigame is done: <see cref="Score"/> is how evenly the mill was turned, 0 to 1.</summary>
[Serializable, NetSerializable]
public sealed class WGMillGrindMessage(float score) : BoundUserInterfaceMessage
{
    public readonly float Score = score;
}

/// <summary>The plating minigame is done: <see cref="Score"/> is how neatly the dish was laid out, 0 to 1.</summary>
[Serializable, NetSerializable]
public sealed class WGPlatterPlateMessage(float score) : BoundUserInterfaceMessage
{
    public readonly float Score = score;
}
