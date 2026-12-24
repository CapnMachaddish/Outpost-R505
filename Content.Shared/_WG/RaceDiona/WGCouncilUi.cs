using Content.Shared.Actions;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>The window of whoever has the body, and the window of a mind in a seat.</summary>
[Serializable, NetSerializable]
public enum WGCouncilUiKey : byte
{
    Body,
    Seat,
}

[Serializable, NetSerializable]
public enum WGSeatStatus : byte
{
    Closed,
    Open,
    Taken,
}

/// <summary>A seat as whoever has the body sees it.</summary>
[Serializable, NetSerializable]
public sealed class WGSeatInfo(WGNymphPart part, WGSeatStatus status, bool hushed, bool walks, bool owner, bool offerable)
{
    public readonly WGNymphPart Part = part;
    public readonly WGSeatStatus Status = status;
    public readonly bool Hushed = hushed;
    public readonly bool Walks = walks;

    /// <summary>Whether the one whose body it is sits here. They can't be sent away.</summary>
    public readonly bool Owner = owner;

    /// <summary>Whether the body can be offered to this mind.</summary>
    public readonly bool Offerable = offerable;
}

[Serializable, NetSerializable]
public sealed class WGCouncilState(List<WGSeatInfo> seats, bool borrower, bool inward, WGNymphPart? asked) : BoundUserInterfaceState
{
    public readonly List<WGSeatInfo> Seats = seats;

    /// <summary>Whether whoever looks has the body for a time only, and can do no more than give it back.</summary>
    public readonly bool Borrower = borrower;

    public readonly bool Inward = inward;

    /// <summary>The seat that has been offered the body and hasn't answered.</summary>
    public readonly WGNymphPart? Asked = asked;
}

/// <summary>What a mind in a seat can answer or do.</summary>
[Serializable, NetSerializable]
public sealed class WGCouncilSeatState(string body, bool offered, bool forGood, int minutes, bool canTakeBack) : BoundUserInterfaceState
{
    public readonly string Body = body;
    public readonly bool Offered = offered;
    public readonly bool ForGood = forGood;

    /// <summary>For how long, or 0 for until it is taken back.</summary>
    public readonly int Minutes = minutes;

    public readonly bool CanTakeBack = canTakeBack;
}

[Serializable, NetSerializable]
public enum WGSeatOrder : byte
{
    Open,
    Empty,
    Hush,
    Walk,
}

/// <summary>Opens, empties or hushes a seat, or has its mind walk the nymph when it is sent out.</summary>
[Serializable, NetSerializable]
public sealed class WGSeatOrderMessage(WGNymphPart part, WGSeatOrder order) : BoundUserInterfaceMessage
{
    public readonly WGNymphPart Part = part;
    public readonly WGSeatOrder Order = order;
}

/// <summary>Speaks to the council alone, or aloud again.</summary>
[Serializable, NetSerializable]
public sealed class WGSpeakInwardMessage : BoundUserInterfaceMessage;

/// <summary>Offers the body to a mind in a seat, for some minutes, until it is taken back (0), or for good.</summary>
[Serializable, NetSerializable]
public sealed class WGOfferBodyMessage(WGNymphPart part, int minutes, bool forGood) : BoundUserInterfaceMessage
{
    public readonly WGNymphPart Part = part;
    public readonly int Minutes = minutes;
    public readonly bool ForGood = forGood;
}

/// <summary>A borrower gives the body back.</summary>
[Serializable, NetSerializable]
public sealed class WGGiveBodyBackMessage : BoundUserInterfaceMessage;

/// <summary>A mind in a seat takes the body it was offered, or doesn't.</summary>
[Serializable, NetSerializable]
public sealed class WGAnswerOfferMessage(bool yes) : BoundUserInterfaceMessage
{
    public readonly bool Yes = yes;
}

/// <summary>Whoever lent the body takes it back.</summary>
[Serializable, NetSerializable]
public sealed class WGTakeBodyBackMessage : BoundUserInterfaceMessage;

/// <summary>A mind in a seat speaks through the mouth, or inside the head again.</summary>
public sealed partial class WGSpeakAloudActionEvent : InstantActionEvent;

/// <summary>Opens the window of a seat.</summary>
public sealed partial class WGCouncilWindowActionEvent : InstantActionEvent;

/// <summary>Whoever lent the body takes it back at once.</summary>
public sealed partial class WGTakeBodyBackActionEvent : InstantActionEvent;
