using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Lattice;

/// <summary>A painted strike's or the Hymnbreaker's mark; the client tethers it to the anchor core.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGLatticeMarkComponent : Component
{
    /// <summary>The anchor core the tethers run from.</summary>
    [AutoNetworkedField]
    public EntityUid? Source;

    /// <summary>When the strike lands.</summary>
    [AutoNetworkedField]
    public TimeSpan FireAt;

    /// <summary>How long the mark charges, in seconds.</summary>
    [AutoNetworkedField]
    public float ChargeSeconds = 6f;

    /// <summary>A Hymnbreaker mark: one thick tether, a heavier charge.</summary>
    [AutoNetworkedField]
    public bool Heavy;
}

/// <summary>Marks a glyph missile for its client trail.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGLatticeGlyphVisualsComponent : Component;

/// <summary>What an anchor's lance of light was.</summary>
[Serializable, NetSerializable]
public enum WGLatticeLance : byte
{
    /// <summary>A painted strike, one lance to each mark.</summary>
    Strike,

    /// <summary>The Hymnbreaker: one lance, far heavier.</summary>
    Hymn,

    /// <summary>A live beam lashing out at a ship on it.</summary>
    Lash,
}

/// <summary>Lances of light from an anchor or a beam into points of space.</summary>
[Serializable, NetSerializable]
public sealed class WGLatticeLanceEvent(MapId map, Vector2 from, List<Vector2> to, WGLatticeLance kind) : EntityEventArgs
{
    public readonly MapId Map = map;
    public readonly Vector2 From = from;
    public readonly List<Vector2> To = to;
    public readonly WGLatticeLance Kind = kind;
}

/// <summary>What tore reality at a point.</summary>
[Serializable, NetSerializable]
public enum WGLatticeTear : byte
{
    /// <summary>A lance or glyph landed on a hull.</summary>
    Hull,

    /// <summary>A lance or glyph was stopped by a shield.</summary>
    Shield,

    /// <summary>Something torn out of place or set down here: a rejected ship, the anchor's drones.</summary>
    Rift,

    /// <summary>A Scion's Ward broke under the anchor's fire.</summary>
    Shatter,
}

/// <summary>Reality torn at a point by the Lattice, for every screen on the map.</summary>
[Serializable, NetSerializable]
public sealed class WGLatticeTearEvent(MapId map, Vector2 at, WGLatticeTear kind) : EntityEventArgs
{
    public readonly MapId Map = map;
    public readonly Vector2 At = at;
    public readonly WGLatticeTear Kind = kind;
}

/// <summary>A ship thrown out by an anchor: a rift between the two points.</summary>
[Serializable, NetSerializable]
public sealed class WGLatticeRejectEvent(MapId map, Vector2 from, Vector2 to) : EntityEventArgs
{
    public readonly MapId Map = map;
    public readonly Vector2 From = from;
    public readonly Vector2 To = to;
}

/// <summary>A reality wave leaving an anchor that is fighting.</summary>
[Serializable, NetSerializable]
public sealed class WGLatticeWaveEvent(MapId map, Vector2 origin, float speed, float reach) : EntityEventArgs
{
    public readonly MapId Map = map;
    public readonly Vector2 Origin = origin;
    public readonly float Speed = speed;
    public readonly float Reach = reach;
}

/// <summary>Shared timings for the Lattice's effects.</summary>
public static class WGLatticeWrathMath
{
    /// <summary>How long a lance stays on screen, burning out, in seconds.</summary>
    public const float LanceSeconds = 1.1f;

    /// <summary>How long a Hymnbreaker lance stays on screen, in seconds.</summary>
    public const float HymnSeconds = 2.2f;

    /// <summary>How long a tear stays open, in seconds.</summary>
    public const float TearSeconds = 1.6f;

    /// <summary>How long a rejection's rift stays, in seconds.</summary>
    public const float RiftSeconds = 1.4f;

    /// <summary>How wide a wave's front is, in metres.</summary>
    public const float WaveWidth = 22f;
}
