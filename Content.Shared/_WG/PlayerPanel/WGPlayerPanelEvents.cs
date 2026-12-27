using Robust.Shared.Serialization;

namespace Content.Shared._WG.PlayerPanel;

/// <summary>
/// Server to staff: bodies and ghosts that belong to a player, or did last. The right-click menu offers the panel on
/// them without asking the server, and the message names no account.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelBodiesEvent(List<NetEntity> bodies, bool full) : EntityEventArgs
{
    public readonly List<NetEntity> Bodies = bodies;

    /// <summary>Forget the ones sent before.</summary>
    public readonly bool Full = full;
}

/// <summary>
/// Server to staff: every body with a mind of its own that somebody else is visiting. The panel is on the visitor then, so
/// View Variables stays on the body itself.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelVisitedEvent(List<NetEntity> bodies) : EntityEventArgs
{
    public readonly List<NetEntity> Bodies = bodies;
}

/// <summary>Staff to server: open the panel on whoever has, or last had, this body.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelOpenEvent(NetEntity body) : EntityEventArgs
{
    public readonly NetEntity Body = body;
}
