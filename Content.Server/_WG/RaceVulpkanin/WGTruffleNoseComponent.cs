using Content.Shared.Random;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>A nose that now and then catches something good under planet ground, for its paws to dig up.</summary>
[RegisterComponent, Access(typeof(WGTruffleSystem))]
public sealed partial class WGTruffleNoseComponent : Component
{
    /// <summary>The least time between finds, dug up or missed.</summary>
    [DataField]
    public TimeSpan FindEvery = TimeSpan.FromMinutes(5);

    /// <summary>The time before a new body's first find.</summary>
    [DataField]
    public TimeSpan FirstFind = TimeSpan.FromMinutes(2);

    [DataField]
    public TimeSpan DigDelay = TimeSpan.FromSeconds(5);

    [DataField]
    public ProtoId<WeightedRandomEntityPrototype> Finds = "WGTruffleFinds";

    /// <summary>Whether its owner wants to be told. Turned off and on by a verb on themselves.</summary>
    [DataField]
    public bool Noticing = true;

    /// <summary>The ground the current find is under, or null for none.</summary>
    [ViewVariables]
    public EntityUid? Ground;

    [ViewVariables]
    public Vector2i Tile;

    /// <summary>Whether the owner has been told of the current find, and that it is in reach. Later cues are only shown.</summary>
    [ViewVariables]
    public bool ToldNear;

    [ViewVariables]
    public bool ToldHere;

    /// <summary>When the current find is lost.</summary>
    [ViewVariables]
    public TimeSpan Until;

    [ViewVariables]
    public TimeSpan NextFind;
}
