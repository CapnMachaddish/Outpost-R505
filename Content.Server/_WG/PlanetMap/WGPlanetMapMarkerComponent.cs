using Content.Shared._WG.PlanetMap;

namespace Content.Server._WG.PlanetMap;

/// <summary>
/// On a site signal that belongs to no placed site, such as a wild hive's: puts it on its ground's planet map as this
/// kind once identified, and as an unknown signal until then.
/// </summary>
[RegisterComponent]
public sealed partial class WGPlanetMapMarkerComponent : Component
{
    [DataField]
    public WGPlanetMapSiteKind Kind = WGPlanetMapSiteKind.Building;
}
