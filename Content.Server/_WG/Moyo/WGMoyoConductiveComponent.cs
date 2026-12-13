namespace Content.Server._WG.Moyo;

/// <summary>
/// A wet, salty body with no dry skin: current runs through all of it, so electric stuns land harder and last
/// longer. Driven by WGMoyoConductiveSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoConductiveComponent : Component
{
    /// <summary>Multiplier on stamina damage from a stun baton or an energy stun bolt.</summary>
    [DataField]
    public float StaminaMultiplier = 1.5f;

    /// <summary>Multiplier on the stun and knockdown of a taser bolt and anything else that stuns on contact.</summary>
    [DataField]
    public float StunMultiplier = 1.5f;

    /// <summary>Stamina damage an electrocution deals on top of its shock, scaled by how much current got through.</summary>
    [DataField]
    public float ElectrocutionStamina = 40f;
}
