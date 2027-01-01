using System.Linq;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// The colour a character's speech has where the player typed none: one colour, or a row of them that blends across the
/// message. Kept in the profile as hex codes with commas between; empty for none.
/// </summary>
public static class WGVoiceColor
{
    /// <summary>The longest stored text that can be real, so a profile can't carry more.</summary>
    private const int MaxLength = 160;

    /// <summary>The text in its one stored form, or empty when it isn't a row of colours.</summary>
    public static string Validate(string? stored)
    {
        return Write(Read(stored));
    }

    /// <summary>The colours in a stored text; none when it is empty or can't be read.</summary>
    public static int[] Read(string? stored)
    {
        return !string.IsNullOrWhiteSpace(stored)
               && stored.Length <= MaxLength
               && WGChatStyle.TryReadColors(stored, out var colors)
               && colors.Length <= WGChatStyle.MaxGradientColors
            ? colors
            : Array.Empty<int>();
    }

    /// <summary>The colours as stored text.</summary>
    public static string Write(IEnumerable<int> colors)
    {
        return string.Join(",", colors.Select(WGChatStyle.Hex));
    }
}
