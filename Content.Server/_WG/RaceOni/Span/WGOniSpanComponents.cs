using Robust.Shared.Map;

namespace Content.Server._WG.RaceOni.Span;

/// <summary>An Oni with a ship in each hand.</summary>
[RegisterComponent]
public sealed partial class WGOniSpanComponent : Component
{
    /// <summary>The hull they stand on and the one they reached for.</summary>
    [ViewVariables]
    public EntityUid Near;

    [ViewVariables]
    public EntityUid Far;

    /// <summary>Where they stand, and where people come out on the far side.</summary>
    [ViewVariables]
    public EntityCoordinates NearSpot;

    [ViewVariables]
    public EntityCoordinates FarSpot;

    [ViewVariables]
    public EntityUid NearHold;

    [ViewVariables]
    public EntityUid FarHold;

    [ViewVariables]
    public EntityUid Grip;

    [ViewVariables]
    public EntityUid Rope;

    /// <summary>How far apart the two spots were at first.</summary>
    [ViewVariables]
    public float Distance;

    [ViewVariables]
    public TimeSpan Ends;

    [ViewVariables]
    public TimeSpan NextStrain;
}

/// <summary>The hand of an Oni on the far hull.</summary>
[RegisterComponent]
public sealed partial class WGOniGripComponent : Component
{
    [ViewVariables]
    public EntityUid Holder;
}

/// <summary>A ship an Oni held a moment ago. Nobody can take hold of it again until <see cref="Until"/>.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGOniLooseHullComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>An Oni whose grip broke, with a moment left to go with the other hull.</summary>
[RegisterComponent]
public sealed partial class WGOniOtherHullComponent : Component
{
    [ViewVariables]
    public EntityCoordinates Spot;

    [ViewVariables]
    public TimeSpan Until;
}
