using System.Linq;
using System.Text;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>
/// A player's named row of colours for styled chat. Saved and shared as text, one to a line:
/// <c>Ember: #ff4000, #ffc040</c>.
/// </summary>
public sealed record WGChatPalette(string Name, int[] Colors)
{
    public const int MaxNameLength = 24;

    /// <summary>The most palettes a player keeps.</summary>
    public const int MaxPalettes = 16;

    /// <summary>The palette as a line of text.</summary>
    public override string ToString()
    {
        return $"{Name}: {string.Join(", ", Colors.Select(WGChatStyle.Hex))}";
    }

    /// <summary>
    /// The palettes in a text, one to a line, at most <paramref name="limit"/> names; a line that isn't one is skipped and
    /// a name seen again replaces the first.
    /// </summary>
    public static List<WGChatPalette> ReadAll(string text, int limit = MaxPalettes)
    {
        var palettes = new List<WGChatPalette>();
        // Where each name is, since a pasted text can have any number of lines.
        var places = new Dictionary<string, int>();
        foreach (var line in text.Split('\n'))
        {
            if (Read(line) is not { } palette)
                continue;

            if (places.TryGetValue(palette.Name, out var place))
            {
                palettes[place] = palette;
            }
            else if (palettes.Count < limit)
            {
                places[palette.Name] = palettes.Count;
                palettes.Add(palette);
            }
        }

        return palettes;
    }

    /// <summary>The palettes as text, for <see cref="ReadAll"/>.</summary>
    public static string WriteAll(IEnumerable<WGChatPalette> palettes)
    {
        return string.Join("\n", palettes);
    }

    /// <summary>Adds a palette, or replaces the one with its name. False when the list already has <paramref name="limit"/>.</summary>
    public static bool Put(List<WGChatPalette> palettes, WGChatPalette palette, int limit = MaxPalettes)
    {
        var index = palettes.FindIndex(p => p.Name == palette.Name);
        if (index >= 0)
        {
            palettes[index] = palette;
            return true;
        }

        if (palettes.Count >= limit)
            return false;

        palettes.Add(palette);
        return true;
    }

    /// <summary>A name as a palette can have it: one line, no colon, not too long.</summary>
    public static string CleanName(string name)
    {
        var cleaned = new StringBuilder();
        foreach (var character in name.Trim())
        {
            if (character != ':' && !char.IsControl(character) && cleaned.Length < MaxNameLength)
                cleaned.Append(character);
        }

        return cleaned.ToString().Trim();
    }

    private static WGChatPalette? Read(string line)
    {
        var colon = line.LastIndexOf(':');
        if (colon < 0)
            return null;

        var name = CleanName(line.Substring(0, colon));
        return name.Length > 0
               && WGChatStyle.TryReadColors(line.Substring(colon + 1), out var colors)
               && colors.Length <= WGChatStyle.MaxGradientColors
            ? new WGChatPalette(name, colors)
            : null;
    }
}
