using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfden;

/// <summary>What a hub's stone looks like.</summary>
[Serializable, NetSerializable]
public enum WGDenStoneVisuals : byte
{
    Mood,
    Wear,
}

/// <summary>How the stone is. People can't tell it what to be; it comes from its causes.</summary>
[Serializable, NetSerializable]
public enum WGDenStoneMood : byte
{
    Asleep,
    Restless,
    Awake,
}

/// <summary>How much harm the stone has taken.</summary>
[Serializable, NetSerializable]
public enum WGDenStoneWear : byte
{
    Whole,
    Marked,
    Scarred,
}