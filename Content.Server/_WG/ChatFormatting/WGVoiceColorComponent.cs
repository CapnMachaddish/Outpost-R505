namespace Content.Server._WG.ChatFormatting;

/// <summary>The colours of a character's speech, set from their profile; a message they colour themselves wins.</summary>
[RegisterComponent]
public sealed partial class WGVoiceColorComponent : Component
{
    /// <summary>Colours as <c>0xRRGGBB</c>, blended across each message.</summary>
    [DataField]
    public int[] Colors = Array.Empty<int>();
}
