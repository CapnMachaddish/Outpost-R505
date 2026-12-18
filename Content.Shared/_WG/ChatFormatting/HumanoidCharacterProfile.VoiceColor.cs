using Content.Shared._WG.ChatFormatting;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>The colours of this character's speech, as <see cref="WGVoiceColor"/> stores them; empty for none.</summary>
    [DataField]
    public string VoiceColor { get; set; } = string.Empty;

    /// <summary>Copy of this profile with the given voice colours.</summary>
    public HumanoidCharacterProfile WithVoiceColor(string colors)
    {
        return new(this) { VoiceColor = colors };
    }
}
