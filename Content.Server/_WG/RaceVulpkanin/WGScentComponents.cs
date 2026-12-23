using Content.Shared._WG.RaceVulpkanin;
using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>
/// A body that leaves a scent behind it: every player's, and a creature's for as long as its last bleeding can be
/// followed. The scent is a number that says nothing about whose it is, and a wash gives the body a new one.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGScentTrailSystem))]
public sealed partial class WGScentSourceComponent : Component
{
    [ViewVariables]
    public int Scent;

    /// <summary>Whether the scent is on anything yet. An unused one needs no replacing.</summary>
    [ViewVariables]
    public bool Used;

    [ViewVariables]
    public EntityUid LastGrid;

    [ViewVariables]
    public Vector2i LastTile;

    /// <summary>Standing in water deep enough to leave nothing.</summary>
    [ViewVariables]
    public bool Wading;

    /// <summary>A creature that was given this by bleeding, and loses it once that is old.</summary>
    [ViewVariables]
    public bool Creature;

    [ViewVariables]
    public TimeSpan LastBled;
}

/// <summary>The scents of the last few people who held an item, newest last.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGScentTrailSystem))]
public sealed partial class WGItemScentComponent : Component
{
    [ViewVariables]
    public List<int> Holders = new();
}

/// <summary>Picks a scent up from a thing, a pool of blood or a person, and sees the trail it left.</summary>
[RegisterComponent, Access(typeof(WGScentTrackingSystem))]
public sealed partial class WGScentTrackerComponent : Component
{
    [DataField]
    public TimeSpan TakeDelay = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan TrackFor = TimeSpan.FromMinutes(2);

    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGScent";

    /// <summary>The scent being followed.</summary>
    [ViewVariables]
    public int? Scent;

    [ViewVariables]
    public TimeSpan Until;

    /// <summary>The wisps last sent, so the same ones aren't sent twice.</summary>
    [ViewVariables]
    public List<WGWisp> Sent = new();

    [ViewVariables]
    public EntityUid SentGrid;

    [ViewVariables]
    public TimeSpan SentAt;
}

/// <summary>Raised on whatever a shower or soap washed, itself and each thing worn or held.</summary>
[ByRefEvent]
public readonly record struct WGScentWashedEvent;
