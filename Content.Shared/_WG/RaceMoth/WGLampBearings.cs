using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceMoth;

/// <summary>Settles to feel for light.</summary>
public sealed partial class WGLampBearingsActionEvent : InstantActionEvent;

/// <summary>Raised on a body that has kept still for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGLampBearingsDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// The lights one player felt, sent to them alone, once. It holds what the glows show and no more: the tile of a light
/// near by, and only a rough direction for one farther off. Nothing says what kind of light it is or whose.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGLampGlowsEvent(NetEntity ground, List<Vector2i> near, List<byte> far, TimeSpan duration) : EntityEventArgs
{
    /// <summary>How many directions a far light is sorted into, all the way round.</summary>
    public const int Directions = 36;

    /// <summary>The grid the player stands on. Tiles and directions are its own, so the glows turn with a ship.</summary>
    public readonly NetEntity Ground = ground;

    public readonly List<Vector2i> Near = near;

    public readonly List<byte> Far = far;

    public readonly TimeSpan Duration = duration;

    /// <summary>The middle of a far light's direction, on the grid.</summary>
    public static Angle DirectionOf(byte far)
    {
        return new Angle((far + 0.5) * Math.Tau / Directions);
    }

    /// <summary>The direction a spot lies in, on the grid.</summary>
    public static byte DirectionTo(System.Numerics.Vector2 offset)
    {
        var turn = Math.Atan2(offset.Y, offset.X) / Math.Tau;
        return (byte) ((int) Math.Floor((turn + 1) * Directions) % Directions);
    }
}
