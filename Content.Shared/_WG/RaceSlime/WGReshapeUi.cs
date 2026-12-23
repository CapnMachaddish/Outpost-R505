using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSlime;

[Serializable, NetSerializable]
public enum WGReshapeUiKey : byte
{
    Key,
}

/// <summary>How far a slime has stretched or settled from the height it came with, and how far it can go, in percent.</summary>
[Serializable, NetSerializable]
public sealed class WGReshapeState(int shift, int lowest, int highest) : BoundUserInterfaceState
{
    public readonly int Shift = shift;
    public readonly int Lowest = lowest;
    public readonly int Highest = highest;
}

/// <summary>Asks for another hairstyle, by the ID of its marking.</summary>
[Serializable, NetSerializable]
public sealed class WGReshapeHairMessage(string hair) : BoundUserInterfaceMessage
{
    public readonly string Hair = hair;
}

/// <summary>Asks for another height, in percent from the one the character came with.</summary>
[Serializable, NetSerializable]
public sealed class WGReshapeHeightMessage(int shift) : BoundUserInterfaceMessage
{
    public readonly int Shift = shift;
}

/// <summary>Raised on a slime once it has worked itself into another hairstyle or height, or stopped.</summary>
[Serializable, NetSerializable]
public sealed partial class WGReshapeDoAfterEvent : DoAfterEvent
{
    /// <summary>The new hairstyle, or null when it is the height that changes.</summary>
    public string? Hair;

    public int Shift;

    public override DoAfterEvent Clone() => this;
}
