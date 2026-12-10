namespace Content.Shared._WG.MeleeCombat;

/// <summary>
/// A body with no stamina that pays for its melee swings from its power cell instead, such as a cyborg. Swings cost what
/// they would cost a fighter's stamina, light chains included, converted to charge.
/// </summary>
[RegisterComponent]
public sealed partial class WGMeleeCellPoweredComponent : Component
{
    /// <summary>
    /// Joules of cell charge per point of stamina a swing would cost. At 1, a full stamina bar of swinging takes about a
    /// seventh of a medium cell, or three minutes of a cyborg's idle draw.
    /// </summary>
    [DataField]
    public float ChargePerStamina = 1f;

    /// <summary>Light swings in a row, which cost more the longer the chain runs.</summary>
    [ViewVariables]
    public int LightChain;

    [ViewVariables]
    public TimeSpan LightChainResetAt;
}

/// <summary>
/// Asks whether a cell-powered body can pay <see cref="Charge"/> for a swing, or pays it. The server answers; a client
/// leaves it allowed, as it doesn't know the cell's charge.
/// </summary>
[ByRefEvent]
public record struct WGMeleeCellChargeEvent(float Charge, bool Pay)
{
    public bool Allowed = true;
}
