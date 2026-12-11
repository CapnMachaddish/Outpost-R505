namespace Content.Server._WG.BloodChemistry;

/// <summary>
/// Granted by a blood meal: scales the heat a body exchanges with its surroundings, so it warms or cools more slowly
/// (below 1) or faster (above 1). The body's own metabolic heat is not touched.
/// </summary>
[RegisterComponent, Access(typeof(WGBloodMealSystem))]
public sealed partial class WGBloodMealInsulationComponent : Component
{
    /// <summary>Multiplier on heat taken in from warmer surroundings.</summary>
    [DataField]
    public float HeatingCoefficient = 1f;

    /// <summary>Multiplier on heat lost to colder surroundings.</summary>
    [DataField]
    public float CoolingCoefficient = 1f;
}
