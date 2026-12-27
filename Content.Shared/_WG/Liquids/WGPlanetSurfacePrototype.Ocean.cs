using System.Numerics;
using Content.Shared._DV.Planet;
using Content.Shared._WG.Liquids;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Planets;

public sealed partial class WGPlanetSurfacePrototype
{
    private static readonly ProtoId<PlanetPrototype>? DefaultSeabed = "WGNerisSeabed";

    /// <summary>Derive underwater terrain from the surface's tile layers.</summary>
    [DataField]
    public bool AutomaticSeabed;

    [DataField("seabed")]
    private ProtoId<PlanetPrototype>? _seabed;

    /// <summary>Optional custom underwater planet. Automatic terrain defaults to Neris's water and lighting.</summary>
    public ProtoId<PlanetPrototype>? Seabed => _seabed ?? (AutomaticSeabed ? DefaultSeabed : null);

    /// <summary>Radius of dry terrain reserved for landing, in tiles.</summary>
    [DataField]
    public float LandingIsland;

    /// <summary>Open sea temperature at the surface in kelvin. Null follows the world's air and season, like a lake.</summary>
    [DataField]
    public float? SeaTemperature;

    /// <summary>Sea temperature in kelvin at <see cref="WGWaterTemperature.DeepDepth"/> and below.</summary>
    [DataField]
    public float DeepSeaTemperature = WGWaterTemperature.Deep;

    /// <summary>Additional island centres in tiles relative to the landing site, in site placement order.</summary>
    [DataField]
    public Vector2[] IslandOffsets = Array.Empty<Vector2>();
}
