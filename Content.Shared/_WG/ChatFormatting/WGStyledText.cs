using System.Linq;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// Words and the styling a player gave each character of them. <see cref="Styles"/> is null when the message has none.
/// </summary>
public readonly record struct WGStyledText(string Text, WGCharStyle[]? Styles = null)
{
    /// <summary>The parts one after another, each with its own styling.</summary>
    public static WGStyledText Concat(params WGStyledText[] parts)
    {
        var text = string.Concat(parts.Select(part => part.Text));
        if (parts.All(part => part.Styles == null))
            return new WGStyledText(text);

        var styles = new List<WGCharStyle>(text.Length);
        foreach (var part in parts)
        {
            styles.AddRange(part.Styles ?? new WGCharStyle[part.Text.Length]);
        }

        return new WGStyledText(text, styles.ToArray());
    }

    /// <summary>Part of the words, with their styling.</summary>
    public WGStyledText Slice(int start, int length)
    {
        if (Styles == null)
            return new WGStyledText(Text.Substring(start, length));

        var styles = new WGCharStyle[length];
        Array.Copy(Styles, start, styles, 0, length);
        return new WGStyledText(Text.Substring(start, length), styles);
    }

    /// <summary>The same styling over <paramref name="text"/>, what the words became; see <see cref="WGStyleAlign"/>.</summary>
    public WGStyledText AlignTo(string text)
    {
        return new WGStyledText(text, Styles == null ? null : WGStyleAlign.Map(Text, Styles, text));
    }
}
