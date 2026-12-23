using Robust.Shared.Serialization;

namespace Content.Shared._WG.JoinQueue;

/// <summary>Sent by a client in the lobby whose player has used the mouse or keyboard lately. The server sees no input there otherwise.</summary>
[Serializable, NetSerializable]
public sealed class LobbyActivityEvent : EntityEventArgs;

/// <summary>Tells a client it is about to be disconnected for its player's inactivity in the lobby.</summary>
[Serializable, NetSerializable]
public sealed class LobbyIdleWarningEvent : EntityEventArgs;
