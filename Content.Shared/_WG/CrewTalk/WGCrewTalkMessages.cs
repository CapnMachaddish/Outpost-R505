using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.CrewTalk;

/// <summary>A message to a crew's host, or the host's answer to a player who wrote first.</summary>
[Serializable, NetSerializable]
public sealed class WGCrewTalkSendEvent(int crew, NetUserId? guest, string text) : EntityEventArgs
{
    public readonly int Crew = crew;
    /// <summary>The player a host answers, or null when the sender is the one asking.</summary>
    public readonly NetUserId? Guest = guest;
    public readonly string Text = text;
}

/// <summary>A host takes no more messages from a player about this crew.</summary>
[Serializable, NetSerializable]
public sealed class WGCrewTalkStopEvent(int crew, NetUserId guest) : EntityEventArgs
{
    public readonly int Crew = crew;
    public readonly NetUserId Guest = guest;
}

/// <summary>One line of an exchange, sent to both of its players.</summary>
[Serializable, NetSerializable]
public sealed class WGCrewTalkLineEvent(int crew, NetUserId? guest, string crewName, string other, bool own, string text) : EntityEventArgs
{
    public readonly int Crew = crew;
    /// <summary>The player asking when the recipient is the host, or null when the recipient is the one asking.</summary>
    public readonly NetUserId? Guest = guest;
    public readonly string CrewName = crewName;
    /// <summary>The character name of the other player.</summary>
    public readonly string Other = other;
    /// <summary>Whether the recipient wrote the line.</summary>
    public readonly bool Own = own;
    public readonly string Text = text;
}

/// <summary>Why the recipient's message didn't go through; the text goes back in their box.</summary>
[Serializable, NetSerializable]
public sealed class WGCrewTalkRefusedEvent(int crew, NetUserId? guest, WGCrewTalkRefusal reason, string text) : EntityEventArgs
{
    public readonly int Crew = crew;
    public readonly NetUserId? Guest = guest;
    public readonly WGCrewTalkRefusal Reason = reason;
    public readonly string Text = text;
}
