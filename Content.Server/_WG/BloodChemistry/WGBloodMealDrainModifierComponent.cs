namespace Content.Server._WG.BloodChemistry;

/// <summary>
/// Granted by a blood meal: multiplies how fast a blood drinker's pool drains. The drinker's own system reads it; this
/// module does nothing with it.
/// </summary>
[RegisterComponent]
public sealed partial class WGBloodMealDrainModifierComponent : Component
{
    /// <summary>Multiplier on the drain: above 1 drains faster, below 1 slower.</summary>
    [DataField]
    public float Multiplier = 1f;
}
