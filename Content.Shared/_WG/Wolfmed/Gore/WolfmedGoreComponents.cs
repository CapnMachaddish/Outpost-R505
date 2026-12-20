using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfmed.Gore;

/// <summary>One short-lived, grid-relative spray for nearby clients. Persistent marks replicate separately.</summary>
[Serializable, NetSerializable]
public sealed class WolfmedSprayEvent : EntityEventArgs
{
    public NetEntity Parent;
    public Vector2 Origin;
    public float Angle;
    public float Distance;
    public float Travel;
    public Color Color;
    public string State = default!;
    public Vector2 Return;
    public bool Slash;
    public Vector2 Wings;
}

/// <summary>Legacy standalone effect. Combat uses WolfmedSprayEvent.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class WolfmedHitSplatterComponent : Component
{
    /// <summary>
    /// FIX1: which way the spray is going, in world space, radians anticlockwise from +X. An exact angle
    /// rather than a <c>Direction</c>: a hit from the north-east throws blood to the south-west, not west.
    /// The sprite is turned to it, so the state it uses must be one of the RSI's single-direction ones.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Angle;

    /// <summary>How far it travels, in tiles.</summary>
    [DataField, AutoNetworkedField]
    public float Distance = 1f;

    /// <summary>The victim's blood reagent colour. The art is greyscale.</summary>
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    /// <summary>Which of the RSI's spray variants this one uses. Single-direction; see <see cref="Angle"/>.</summary>
    [DataField, AutoNetworkedField]
    public string State = "hitsplatter1_free";

    /// <summary>Seconds the travel takes. Matches the animation the RSI state carries.</summary>
    [DataField, AutoNetworkedField]
    public float Travel = 1.1f;

    /// <summary>Client-local start of the slide. Never networked; a late joiner sees the rest of it.</summary>
    public TimeSpan StartedAt;
}

/// <summary>Legacy standalone splat. Combat stains the struck wall directly.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class WolfmedBloodSplatComponent : Component
{
    /// <summary>The blood reagent colour of whoever it came out of.</summary>
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    /// <summary>Which of the RSI's wall splatters this is.</summary>
    [DataField, AutoNetworkedField]
    public string State = "splatter1";

    /// <summary>
    /// FIX1: which way it faces, in world space, radians anticlockwise from +X: back along the line the
    /// spray came in on. The client snaps it to the nearest direction its own RSI state actually has.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Angle;
}

/// <summary>
/// Marks an entity that space cleaner washes off a tile, the way it purges a cleanable decal. The floor
/// half of a blood splat is a decal and is already covered; this is for the ones that had to be entities.
/// </summary>
[RegisterComponent]
public sealed partial class WolfmedCleanableComponent : Component
{
    /// <summary>Reagent units one of these costs to wash away.</summary>
    [DataField]
    public float CleanCost = 0.5f;
}

/// <summary>
/// Sits on a body that is losing blood fast enough to throw it around, and holds the clock for the next
/// spurt. Added and removed by <c>WolfmedBleedSpurtSystem</c> as the condition comes and goes, so the
/// spurt tick only ever walks bodies that are actually bleeding hard.
/// </summary>
[RegisterComponent]
public sealed partial class WolfmedBleedSpurtComponent : Component
{
    /// <summary>Earliest time the next spurt may happen.</summary>
    [DataField]
    public TimeSpan NextSpurt;
}
