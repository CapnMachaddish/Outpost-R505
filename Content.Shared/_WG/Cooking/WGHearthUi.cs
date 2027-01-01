using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cooking;

[Serializable, NetSerializable]
public enum WGHearthUiKey : byte
{
    Key,
}

/// <summary>How far along something in the pan or the oven is.</summary>
[Serializable, NetSerializable]
public enum WGHeatStage : byte
{
    /// <summary>Still cooking toward what it becomes.</summary>
    Cooking,

    /// <summary>Done, and safe to leave a little longer.</summary>
    Done,

    /// <summary>Starting to smoke; it burns if left.</summary>
    Smoking,

    Burned,

    /// <summary>A secret dish this hearth can't cook.</summary>
    Waiting,

    /// <summary>A garment that takes no heat while something is in it.</summary>
    Paused,
}

/// <summary>Whether the oven can be tended or the pan flipped now, or why not.</summary>
[Serializable, NetSerializable]
public enum WGHearthMind : byte
{
    Ready,
    Cold,
    NothingCooking,
    TooSoon,
}

/// <summary>
/// The hearth window: what fries in the pan, stews in the pot or steeps in the kettle on the hob, and what bakes in
/// the oven, how far along each is, and whether each can be minded now.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGHearthState(bool lit, bool pan, List<WGHeatItemView> frying, WGHearthMind flip, bool oven, List<WGHeatItemView> baking, WGHearthMind tend,
    bool kettle = false, List<string>? steeping = null, WGHearthMind steep = WGHearthMind.NothingCooking,
    bool pot = false, List<string>? stewing = null, WGHearthMind stir = WGHearthMind.NothingCooking)
    : BoundUserInterfaceState
{
    /// <summary>Whether a cooking pot sits on the hob.</summary>
    public readonly bool Pot = pot;

    /// <summary>What is stewing in it, by name.</summary>
    public readonly List<string> Stewing = stewing ?? new List<string>();
    public readonly WGHearthMind Stir = stir;

    /// <summary>Whether a kettle sits on the hob.</summary>
    public readonly bool Kettle = kettle;

    /// <summary>The drinks steeping in it, by name.</summary>
    public readonly List<string> Steeping = steeping ?? new List<string>();
    public readonly WGHearthMind Steep = steep;

    public readonly bool Lit = lit;

    /// <summary>Whether a pan sits on the hob.</summary>
    public readonly bool Pan = pan;
    public readonly List<WGHeatItemView> Frying = frying;
    public readonly WGHearthMind Flip = flip;

    /// <summary>Whether the hearth has an oven.</summary>
    public readonly bool Oven = oven;
    public readonly List<WGHeatItemView> Baking = baking;
    public readonly WGHearthMind Tend = tend;
}

/// <summary>Something in the pan or the oven.</summary>
/// <param name="Prototype">What it is.</param>
/// <param name="Becomes">What it is cooking into, if anything, so the minigames can draw the dish to come.</param>
/// <param name="Cook">Where it is: 0 to 1 cooking, 1 to 2 done, 2 to 3 smoking, 3 burned.</param>
/// <param name="Rate">How much <paramref name="Cook"/> rises each second, so the window can keep the marker moving.</param>
/// <param name="Minded">Whether it has been tended or flipped well enough to come out finer.</param>
[Serializable, NetSerializable]
public sealed record WGHeatItemView(NetEntity Entity, string Name, string? Prototype, string? Becomes, WGHeatStage Stage, float Cook, float Rate, bool Minded);

/// <summary>Takes one thing out of the pan or the oven into the hand.</summary>
[Serializable, NetSerializable]
public sealed class WGHearthTakeMessage(NetEntity item) : BoundUserInterfaceMessage
{
    public readonly NetEntity Item = item;
}

/// <summary>The oven-tending minigame is done: <see cref="Score"/> is the share of the time the heat was kept right.</summary>
[Serializable, NetSerializable]
public sealed class WGOvenTendMessage(float score) : BoundUserInterfaceMessage
{
    public readonly float Score = score;
}

/// <summary>The steeping minigame is done: <see cref="Score"/> is how well the leaves were dunked in time, 0 to 1.</summary>
[Serializable, NetSerializable]
public sealed class WGKettleSteepMessage(float score) : BoundUserInterfaceMessage
{
    public readonly float Score = score;
}

/// <summary>The pan-flipping minigame is done: <see cref="Score"/> is how well the tosses were timed and caught, 0 to 1.</summary>
[Serializable, NetSerializable]
public sealed class WGPanFlipMessage(float score) : BoundUserInterfaceMessage
{
    public readonly float Score = score;
}
