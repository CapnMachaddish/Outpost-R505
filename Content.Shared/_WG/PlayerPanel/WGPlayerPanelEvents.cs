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

/// <summary>Staff to server: open the panel on whoever has, or last had, this body.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelOpenEvent(NetEntity body) : EntityEventArgs
{
    public readonly NetEntity Body = body;
}
