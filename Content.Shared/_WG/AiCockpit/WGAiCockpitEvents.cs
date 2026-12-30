using System.Numerics;
using Content.Shared.Actions;
using Robust.Shared.Input;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.AiCockpit;

/// <summary>Keys an AI has at the helm.</summary>
[KeyFunctions]
public static class WGAiCockpitKeys
{
    /// <summary>Held, the movement keys steer the AI's view and not the ship.</summary>
    public static readonly BoundKeyFunction WGAiFreeEye = "WGAiFreeEye";
}

/// <summary>Raised on an AI when it clicks something, before anything decides whether it may.</summary>
[ByRefEvent]
public readonly record struct WGAiClickedEvent(EntityUid Target);

/// <summary>Why an AI's click did nothing.</summary>
[Serializable, NetSerializable]
public enum WGAiRefusal : byte
{
    NeedsHands,
    NoCamera,
    WireCut,
    NoPower,
    Locked,
    OtherShip,
    CoreLoose,
}

/// <summary>Sent to an AI's player: write this above what they clicked.</summary>
[Serializable, NetSerializable]
public sealed class WGAiRefusalEvent(NetEntity target, WGAiRefusal reason) : EntityEventArgs
{
    public NetEntity Target = target;
    public WGAiRefusal Reason = reason;
}

/// <summary>Sent to an AI's player when Find moves their view: a line to draw from the old place to the new, on the ship.</summary>
[Serializable, NetSerializable]
public sealed class WGAiTrailEvent(NetEntity ship, Vector2 from, Vector2 to) : EntityEventArgs
{
    public NetEntity Ship = ship;
    public Vector2 From = from;
    public Vector2 To = to;
}

/// <summary>Sent by an AI's client as its player presses the free eye key, or lets go of it.</summary>
[Serializable, NetSerializable]
public sealed class WGAiFreeEyeEvent(bool held) : EntityEventArgs
{
    public bool Held = held;
}

/// <summary>An AI opens or closes Find.</summary>
public sealed partial class WGAiFindActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public enum WGAiFindUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum WGAiFoundKind : byte
{
    Room,
    Person,
    Machine,
}

/// <summary>A row of Find: the room it is nearest to if the ship has names for them, how far from the AI's view, and how many there are.</summary>
[Serializable, NetSerializable]
public readonly record struct WGAiFound(WGAiFoundKind Kind, string Name, string? Near, int Distance, int Count);

[Serializable, NetSerializable]
public sealed class WGAiFindState(string text, List<WGAiFound> found) : BoundUserInterfaceState
{
    public string Text = text;
    public List<WGAiFound> Found = found;
}

/// <summary>Searches the AI's ship.</summary>
[Serializable, NetSerializable]
public sealed class WGAiFindMessage(string text) : BoundUserInterfaceMessage
{
    public string Text = text;
}

/// <summary>Moves the AI's view to one of the things last found.</summary>
[Serializable, NetSerializable]
public sealed class WGAiGoToMessage(int index) : BoundUserInterfaceMessage
{
    public int Index = index;
}
