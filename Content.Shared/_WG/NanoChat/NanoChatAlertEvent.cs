using Robust.Shared.Serialization;

namespace Content.Shared._WG.NanoChat;

/// <summary>Tells the client carrying a PDA that a ColoTalk message rang it.</summary>
[Serializable, NetSerializable]
public sealed class NanoChatAlertEvent : EntityEventArgs;
