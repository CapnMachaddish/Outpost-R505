using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.QuickSignals;

/// <summary>Sent by a player who picked a signal on the wheel.</summary>
[Serializable, NetSerializable]
public sealed class WGQuickSignalSendEvent : EntityEventArgs
{
    public ProtoId<WGQuickSignalPrototype> Signal;

    /// <summary>Whether only the sender's crew is to get it.</summary>
    public bool CrewOnly;
}

/// <summary>Sent by a player opening the wheel, which offers crew-only signals to those with a crew.</summary>
[Serializable, NetSerializable]
public sealed class WGQuickSignalCrewRequestEvent : EntityEventArgs;

/// <summary>The answer: whether the player has a crew to signal.</summary>
[Serializable, NetSerializable]
public sealed class WGQuickSignalCrewEvent : EntityEventArgs
{
    public bool InCrew;
}

/// <summary>Sent to each player whose radio picked a signal up, and back to its sender.</summary>
[Serializable, NetSerializable]
public sealed class WGQuickSignalEvent : EntityEventArgs
{
    public ProtoId<WGQuickSignalPrototype> Signal;

    /// <summary>The sender's name as the radio would give it, so a voice changer holds.</summary>
    public string Sender = string.Empty;

    /// <summary>
    /// Tells apart senders who give the same name, so one's repeat doesn't land on another's notice. It stands for a
    /// body under one name: a disguise gets its own, and so can't be matched to who is under it.
    /// </summary>
    public int Source;

    /// <summary>The ship or station the sender is aboard, unless it or the sender is hiding who they are.</summary>
    public string? Ship;

    /// <summary>True on the copy sent back to the sender.</summary>
    public bool Own;

    /// <summary>Whether it went to the sender's crew alone.</summary>
    public bool CrewOnly;

    /// <summary>
    /// The sender's body, for its icon to pop up over their head; set only for a recipient close enough to see them,
    /// so it says nothing about who is behind a disguise further off.
    /// </summary>
    public NetEntity? Body;

    /// <summary>True on a crewmate's copy, which a busy channel doesn't fold away.</summary>
    public bool Crew;

    /// <summary>Whether <see cref="Position"/> is set.</summary>
    public bool Located;

    /// <summary>Where the sender was on the map when a locating signal went out.</summary>
    public Vector2 Position;

    /// <summary>The map <see cref="Position"/> is on.</summary>
    public NetEntity Map;
}
