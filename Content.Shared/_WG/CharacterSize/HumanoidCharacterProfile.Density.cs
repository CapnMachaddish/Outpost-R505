namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>How heavy the character is for their size, 1 being ordinary.</summary>
    [DataField]
    public float Density { get; set; } = 1f;

    /// <summary>Copy of this profile with another density.</summary>
    public HumanoidCharacterProfile WithDensity(float density)
    {
        return new(this) { Density = density };
    }
}
