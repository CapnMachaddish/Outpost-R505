namespace Content.Shared._WG.Species;

/// <summary>
/// Turns the entity's server-side point light on while it is ignited, so a lit flare counts toward light exposure
/// such as a shadekin's. The client still draws the light from its own visuals.
/// </summary>
[RegisterComponent]
public sealed partial class WGIgnitionLightComponent : Component
{
    /// <summary>Radius the server light takes while lit.</summary>
    [DataField]
    public float Radius = 6f;
}
