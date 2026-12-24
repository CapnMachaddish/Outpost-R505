using System.Numerics;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._WG.Perch;

/// <summary>Something tall that a race able to perch can sit on.</summary>
[RegisterComponent]
public sealed partial class WGPerchSpotComponent : Component
{
    /// <summary>How far above its middle whoever sits there is drawn, in tiles. Zero for a low kind of something tall.</summary>
    [DataField]
    public float Raise = 0.25f;
}

/// <summary>A body that can perch, and what perching is like for its race. How it gets up there is the race's own.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGPercherComponent : Component
{
    /// <summary>Which guns it can fire from a perch.</summary>
    [DataField]
    public WGPerchGuns Guns = WGPerchGuns.None;

    /// <summary>The damage of a single hit that knocks it off; null if no hit does.</summary>
    [DataField]
    public FixedPoint2? HitToFall;

    /// <summary>How long it lies on the floor after it was knocked off. Zero lands it on its feet.</summary>
    [DataField]
    public TimeSpan FallKnockdown = TimeSpan.Zero;
}

/// <summary>Which guns can be fired from a perch.</summary>
public enum WGPerchGuns : byte
{
    None,
    OneHanded,
}

/// <summary>Sitting on something right now, still and at its middle, and drawn above it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
[Access(typeof(SharedWGPerchSystem))]
public sealed partial class WGPerchedComponent : Component
{
    /// <summary>What it sits on.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid Spot;

    /// <summary>How far above its middle it is drawn, in tiles.</summary>
    [DataField, AutoNetworkedField]
    public float Raise;

    /// <summary>Where it came up from, and so where it lands. Null if it came from above.</summary>
    [ViewVariables]
    public EntityCoordinates? From;

    /// <summary>Whether <see cref="From"/> was a safe floor then. Someone who climbed up out of water goes back into it.</summary>
    [ViewVariables]
    public bool FromSafe;

    /// <summary>What the client added to the sprite's offset this frame.</summary>
    [ViewVariables]
    public Vector2 AppliedRaise;

    /// <summary>The offset the client left on the sprite this frame.</summary>
    [ViewVariables]
    public Vector2 WrittenOffset;
}

/// <summary>Someone sits on this right now.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
[Access(typeof(SharedWGPerchSystem))]
public sealed partial class WGPerchTakenComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Sitter;

    /// <summary>Shots not aimed at it go past it for as long as it is taken, and didn't before.</summary>
    [ViewVariables]
    public bool LetsShotsPast;

}
