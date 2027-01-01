namespace Content.Server._WG.Wolfden;

/// <summary>The map of a hub, and what it was made of.</summary>
[RegisterComponent, Access(typeof(WGDenSystem), typeof(WGDenHubSource))]
public sealed partial class WGDenHubComponent : Component
{
    [ViewVariables]
    public WGDenHub Hub;

    /// <summary>Tiles on the road around the clearing, where people can be put.</summary>
    [ViewVariables]
    public List<Vector2i> Arrivals = new();
}