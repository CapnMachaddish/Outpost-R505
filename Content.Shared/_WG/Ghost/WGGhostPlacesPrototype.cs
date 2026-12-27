using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Ghost;

/// <summary>What sorts itself into a section of the ghost menu's Places tab.</summary>
public enum WGGhostPlaceKind : byte
{
    /// <summary>Whatever no other section takes, such as a wreck with somebody aboard.</summary>
    Other,

    /// <summary>A station or ship of the line that a faction staffs or flies the flag of.</summary>
    Faction,

    /// <summary>A Lattice anchor station, or a ship holding part of the sector for a faction.</summary>
    Anchor,

    /// <summary>A station or outpost of no faction.</summary>
    Station,

    /// <summary>A site on the ground of a world.</summary>
    PlanetSite,

    /// <summary>A thing with a warp of its own that isn't a place, such as a vehicle.</summary>
    Object,
}

/// <summary>A family of colour in the ghost menu. Each skin has its own shade of it (<c>WolfgateSkin.Spectrum</c>).</summary>
public enum WGGhostHue : byte
{
    /// <summary>No family: the skin's muted text.</summary>
    None,
    Red,
    Orange,
    Yellow,
    Green,
    Teal,
    Blue,
    Violet,
}

/// <summary>
/// A section of the ghost menu's Places tab. A place sorts itself by what it is (<see cref="Kind"/>); one that belongs
/// elsewhere is named here by its point of interest or game map, or by its entity prototype.
/// </summary>
[Prototype("wgGhostPlaces")]
public sealed partial class WGGhostPlacesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>Its place among the sections, lowest first.</summary>
    [DataField(required: true)]
    public int Order;

    /// <summary>The Font Awesome icon beside each of its places.</summary>
    [DataField]
    public string Icon = "location-dot";

    [DataField]
    public WGGhostHue Hue;

    /// <summary>Whether it starts folded.</summary>
    [DataField]
    public bool Folded;

    /// <summary>What sorts itself into it, or null for only what is named here.</summary>
    [DataField]
    public WGGhostPlaceKind? Kind;

    /// <summary>Point of interest and game map ids that go here whatever they are.</summary>
    [DataField]
    public List<string> Stations = new();

    /// <summary>Entity prototypes with a warp of their own that go here, such as the sector's planets.</summary>
    [DataField]
    public List<EntProtoId> Entities = new();

    /// <summary>
    /// The company a place flies for, by its point of interest or game map id, where the jobs it offers don't settle it.
    /// </summary>
    [DataField]
    public Dictionary<string, string> Companies = new();
}
