using Robust.Shared.Utility;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>What examining the character shows while they play a cyborg, in place of the description. Empty for none.</summary>
    [DataField]
    public string CyborgDescription { get; set; } = string.Empty;

    public HumanoidCharacterProfile WithCyborgDescription(string text)
    {
        return new(this) { CyborgDescription = text };
    }

    /// <summary>Strips formatting tags and cuts the text to the description's length, as the description is.</summary>
    private void EnsureCyborgDescriptionValid()
    {
        // Crafted network data can deliver null.
        var text = FormattedMessage.RemoveMarkupPermissive(CyborgDescription ?? string.Empty);
        CyborgDescription = text.Length > MaxDescLength ? text[..MaxDescLength] : text;
    }
}
