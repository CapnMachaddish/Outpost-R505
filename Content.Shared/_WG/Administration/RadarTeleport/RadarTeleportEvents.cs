using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Administration.RadarTeleport;

/// <summary>
/// A ghost clicked a spot on a mass scanner and asks to be moved there. Ignored for anyone else.
/// </summary>
[Serializable, NetSerializable]
public sealed class RadarTeleportRequestEvent : EntityEventArgs
{
    /// <summary>The radar console whose scanner was clicked.</summary>
    public NetEntity Console;

    public MapCoordinates Target;

    public RadarTeleportRequestEvent(NetEntity console, MapCoordinates target)
    {
        Console = console;
        Target = target;
    }
}
