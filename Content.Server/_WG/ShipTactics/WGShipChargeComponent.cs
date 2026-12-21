namespace Content.Server._WG.ShipTactics;

/// <summary>
/// On a hull that other ships defend, such as a stronghold's hub (<see cref="WGShipTacticsSystem.Protect"/>): what each
/// vessel has lately done to it and its guards, which they stand against and go for.
/// </summary>
[RegisterComponent]
public sealed partial class WGShipChargeComponent : Component
{
    /// <summary>Ship weapon damage each vessel has done to this hull and its guards, fading by half in about 45 s.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, float> Damage = new();

    /// <summary>What a hull's size adds to its threat, from the doctrine of this hull's own pilot.</summary>
    [ViewVariables]
    public float ThreatSize = 0.5f;
}
