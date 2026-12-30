using Content.Shared._WG.RaceOni.Ring;
using Robust.Shared.Map;

namespace Content.Server._WG.RaceOni.Ring;

/// <summary>Someone who drew a ring, called a person into it and waits for the answer.</summary>
[RegisterComponent]
public sealed partial class WGOniRingCallerComponent : Component
{
    [ViewVariables]
    public EntityUid Ring;

    [ViewVariables]
    public EntityUid Asked;

    [ViewVariables]
    public WGOniForfeit Forfeit;

    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>Someone who lost in the ring and owes what they agreed to.</summary>
[RegisterComponent]
public sealed partial class WGOniForfeitOwedComponent : Component
{
    [ViewVariables]
    public EntityUid Winner;

    [ViewVariables]
    public WGOniForfeit Forfeit;

    [ViewVariables]
    public TimeSpan Until;

    /// <summary>How long the mark lasts if they won't pay.</summary>
    [ViewVariables]
    public TimeSpan MarkTime;

    /// <summary>How far they still have to carry the winner, and where on the floor under them they last did.</summary>
    [ViewVariables]
    public float CarryLeft;

    [ViewVariables]
    public EntityCoordinates? CarriedTo;
}

/// <summary>Someone who won in the ring and is owed a forfeit.</summary>
[RegisterComponent]
public sealed partial class WGOniForfeitDueComponent : Component
{
    [ViewVariables]
    public EntityUid Loser;
}

/// <summary>Someone who wouldn't pay a forfeit. People see it when they look at them.</summary>
[RegisterComponent]
public sealed partial class WGOniForfeitRefusedComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>Someone with a title they won in the ring and chose themselves.</summary>
[RegisterComponent]
public sealed partial class WGOniTitleComponent : Component
{
    [ViewVariables]
    public string Title = string.Empty;

    [ViewVariables]
    public TimeSpan Until;
}
