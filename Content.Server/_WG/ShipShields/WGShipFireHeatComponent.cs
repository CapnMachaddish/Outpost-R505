namespace Content.Server._WG.ShipShields;

/// <summary>
/// On a hull: the share of each shot's damage its guns add to its heat, in place of the hull's <c>fireHeat</c>, for a
/// ship whose broadside design fires far more than its heat can carry. A gun's own <see cref="WGShipGunHeatComponent"/>
/// still wins.
/// </summary>
[RegisterComponent]
public sealed partial class WGShipFireHeatComponent : Component
{
    /// <summary>Share of each shot's damage the hull's guns add to its heat.</summary>
    [DataField(required: true)]
    public float DamageShare;
}
