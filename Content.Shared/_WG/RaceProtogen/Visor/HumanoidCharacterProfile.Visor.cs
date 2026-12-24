namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>
    /// The visor made in the creator, as <see cref="Content.Shared._WG.RaceProtogen.Visor.WGVisorCode"/> writes it. Empty for
    /// the one the visor marking draws, and for a species without one.
    /// </summary>
    [DataField]
    public string Visor { get; set; } = string.Empty;

    /// <summary>Copy of this profile with another visor.</summary>
    public HumanoidCharacterProfile WithVisor(string visor)
    {
        return new(this) { Visor = visor };
    }
}
