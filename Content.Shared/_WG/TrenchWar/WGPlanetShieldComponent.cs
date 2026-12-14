namespace Content.Shared._WG.TrenchWar;

/// <summary>On a world's orbit layer: a shield closes over it. Ships come in; nothing goes out.</summary>
[RegisterComponent]
public sealed partial class WGPlanetShieldComponent : Component
{
    /// <summary>What a crew is told when the shield refuses them.</summary>
    [DataField]
    public LocId Refusal = "wg-planet-shield-holds";
}
