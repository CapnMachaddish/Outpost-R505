using Robust.Shared.Serialization;

namespace Content.Shared._WG.ChatInput;

/// <summary>
/// Server to client: the message the player just sent was refused, by a rate limit, a length limit, a mute or a target
/// out of reach. The client puts the text back where it was typed.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGChatRefusedEvent : EntityEventArgs;
