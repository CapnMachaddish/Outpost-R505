using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlanetCities;

/// <summary>What a building lot in a planned hub is for.</summary>
public enum WGHubLotUse : byte
{
    /// <summary>One of the few places people know by name.</summary>
    Landmark,
    Shop,
    Home,

    /// <summary>A home with nobody in it.</summary>
    Shut,
    Ruin,
    Park,
    Garden,
    Empty,
}

/// <summary>Who lives in a hub beside the players.</summary>
public enum WGHubFolk : byte
{
    /// <summary>Its own people, with shops.</summary>
    Residents,

    /// <summary>A few oddballs, and a shop or two.</summary>
    Few,

    /// <summary>Nobody.</summary>
    PlayersOnly,
}

/// <summary>A kind of place a hub can be, such as a dense city or a tent camp. The planner fills it in from a number.</summary>
[Prototype("wgHubForm")]
public sealed partial class WGHubFormPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>How likely it is beside the others.</summary>
    [DataField]
    public float Weight = 1f;

    /// <summary>Set for a place that never has people of its own.</summary>
    [DataField]
    public bool Deserted;

    /// <summary>Tiles of building ground between two streets. Without it there are no streets but the ones out.</summary>
    [DataField]
    public int? Block;

    /// <summary>Tiles across a street.</summary>
    [DataField]
    public int Street = 5;

    /// <summary>Tiles from the middle of a way out to its edge, and how far in radians it may bend.</summary>
    [DataField]
    public float WayHalf = 2.3f;

    [DataField]
    public float WayBend = 1.1f;

    /// <summary>Whether water runs across it.</summary>
    [DataField]
    public bool River;

    /// <summary>Sizes of building lots, the largest first.</summary>
    [DataField]
    public List<Vector2i> Lots = new();

    /// <summary>How often the smallest size is skipped, which leaves yards.</summary>
    [DataField]
    public float Yards = 0.6f;

    /// <summary>Goes over the ground once instead of twice, so more of it stays open.</summary>
    [DataField]
    public bool Loose;

    [DataField]
    public int Landmarks;

    /// <summary>The share of lots that are gardens before anything else is given out.</summary>
    [DataField]
    public float Gardens;

    /// <summary>What the other lots are, and how likely each is.</summary>
    [DataField]
    public Dictionary<WGHubLotUse, float> Uses = new();

    /// <summary>What stands about in a place without lots.</summary>
    [DataField]
    public List<WGHubThing> Things = new();

    /// <summary>How many of them on a hub of 216 by 216 tiles.</summary>
    [DataField]
    public int ThingCount;

    /// <summary>They stand in rings this far apart, within so many tiles of each ring, with so many tiles between them.</summary>
    [DataField]
    public int ThingRing = 18;

    [DataField]
    public int ThingSpread = 6;

    [DataField]
    public int ThingGap = 2;
}

/// <summary>A kind of thing that stands about in a hub: a tent, a fire, an old hull.</summary>
[DataDefinition]
public sealed partial class WGHubThing
{
    /// <summary>What the builder knows it by.</summary>
    [DataField(required: true)]
    public string Kind = "";

    [DataField]
    public float Weight = 1f;

    /// <summary>
    /// The least and the most tiles along its long side, and along its short one. Where there is no room it comes in the
    /// least size.
    /// </summary>
    [DataField(required: true)]
    public Vector2i Long;

    [DataField(required: true)]
    public Vector2i Short;

    /// <summary>Whether somebody can sell things out of it.</summary>
    [DataField]
    public bool Shop = true;
}
