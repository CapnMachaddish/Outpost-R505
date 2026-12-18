namespace Content.Shared._WG.ChatFormatting;

/// <summary>How a character of styled chat moves.</summary>
public enum WGMotion : byte
{
    /// <summary>Stays still.</summary>
    None,

    /// <summary>Trembles in place.</summary>
    Shake,

    /// <summary>Rises and falls along the line.</summary>
    Wave,

    /// <summary>Flickers to other letters and back.</summary>
    Scramble,
}

/// <summary>
/// The styling a player gave one character: a colour, or the drifting rainbow in place of one, and a motion. The default
/// is no styling at all.
/// </summary>
public readonly record struct WGCharStyle(int Value)
{
    private const int ColorMask = 0xFFFFFF;
    private const int ColorBit = 1 << 24;
    private const int RainbowBit = 1 << 25;
    private const int MotionShift = 26;
    private const int RadioVoiceBit = 1 << 28;

    /// <summary>A character in the colour <paramref name="rgb"/>, <c>0xRRGGBB</c>.</summary>
    public static WGCharStyle Colored(int rgb)
    {
        return new WGCharStyle(rgb & ColorMask | ColorBit);
    }

    /// <summary>Whether the character has no styling at all.</summary>
    public bool IsNone => Value == 0;

    /// <summary>Whether the character has a colour of its own; see <see cref="Color"/>.</summary>
    public bool HasColor => (Value & ColorBit) != 0;

    /// <summary>Whether the character is in the drifting rainbow, in place of a colour.</summary>
    public bool Rainbow => (Value & RainbowBit) != 0;

    /// <summary>Whether the colour is the speaker's voice colour on the radio, which a listener shows only if they ask to.</summary>
    public bool RadioVoice => (Value & RadioVoiceBit) != 0;

    /// <summary>The colour as <c>0xRRGGBB</c>; only meant for a character that <see cref="HasColor"/>.</summary>
    public int Color => Value & ColorMask;

    /// <summary>How the character moves.</summary>
    public WGMotion Motion => (WGMotion) (Value >> MotionShift & 3);

    /// <summary>Whether the character changes from one frame to the next.</summary>
    public bool Moves => Rainbow || Motion != WGMotion.None;

    /// <summary>The same motion in the colour <paramref name="rgb"/>, in place of any colour or rainbow.</summary>
    public WGCharStyle WithColor(int rgb)
    {
        return Colored(rgb).WithMotion(Motion);
    }

    /// <summary>The same style, with its colour marked as a voice colour on the radio; see <see cref="RadioVoice"/>.</summary>
    public WGCharStyle WithRadioVoice()
    {
        return new WGCharStyle(Value | RadioVoiceBit);
    }

    /// <summary>The same motion in the rainbow, in place of any colour.</summary>
    public WGCharStyle WithRainbow()
    {
        return new WGCharStyle(RainbowBit).WithMotion(Motion);
    }

    /// <summary>The same colour or rainbow, moving as <paramref name="motion"/> in place of any other motion.</summary>
    public WGCharStyle WithMotion(WGMotion motion)
    {
        return new WGCharStyle(Value & ~(3 << MotionShift) | (int) motion << MotionShift);
    }
}
