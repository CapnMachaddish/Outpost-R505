using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Utility;

namespace Content.Shared._WG.MarkingGlow;

/// <summary>
/// Which parts of a character glow: marking IDs, single colours of a marking (its ID, '#' and the colour's index), and
/// keys for the eyes, hair and anatomy. The keys start with '@', which a stored marking ID can't hold, so they never
/// clash with one. A build that knows only whole markings drops the entries of single colours.
/// </summary>
public static class MarkingGlowRules
{
    public const string Eyes = "@eyes";
    public const string Hair = "@hair";
    public const string FacialHair = "@facial_hair";

    /// <summary>Keys of the anatomy organs that have art (Genitals).</summary>
    public const string Breasts = "@breasts";
    public const string Penis = "@penis";
    public const string Testicles = "@testicles";
    public const string Vagina = "@vagina";

    /// <summary>More than any character wears; crafted data can't make the list any longer.</summary>
    public const int MaxEntries = 128;

    private const char Separator = ';';
    private const char ColorMark = '#';

    /// <summary>What wagging adds to a tail's ID (<c>WaggingComponent.Suffix</c>).</summary>
    private const string WagSuffix = "Animated";

    /// <summary>
    /// The entries worth keeping, sorted and without repeats: the keys, and the IDs and colours of markings in
    /// <paramref name="worn"/>. A null worn list keeps every ID and colour.
    /// </summary>
    public static List<string> Clean(IEnumerable<string>? glow, IEnumerable<Marking>? worn = null)
    {
        if (glow == null)
            return new List<string>();

        var colors = worn?.GroupBy(marking => marking.MarkingId)
            .ToDictionary(same => same.Key, same => same.Max(marking => marking.MarkingColors.Count));
        return glow
            .Where(entry => !string.IsNullOrEmpty(entry) && !entry.Contains(Separator))
            .Where(entry => IsKey(entry) || colors == null || IsWorn(entry, colors))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .Take(MaxEntries)
            .ToList();
    }

    /// <summary>Whether an entry is a worn marking, or a colour that a worn marking has.</summary>
    private static bool IsWorn(string entry, Dictionary<string, int> colors)
    {
        return colors.ContainsKey(entry)
            || TrySplit(entry, out var id, out var color) && colors.TryGetValue(id, out var count) && color < count;
    }

    /// <summary>The entry that makes one colour of a marking glow.</summary>
    public static string ColorEntry(string markingId, int color)
    {
        return $"{markingId}{ColorMark}{color.ToString(CultureInfo.InvariantCulture)}";
    }

    private static bool TrySplit(string entry, [NotNullWhen(true)] out string? id, out int color)
    {
        id = null;
        color = 0;
        var at = entry.LastIndexOf(ColorMark);
        if (at <= 0
            || !int.TryParse(entry[(at + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out color)
            || ColorEntry(entry[..at], color) != entry)
        {
            return false;
        }

        id = entry[..at];
        return true;
    }

    /// <summary>Whether an entry is one of the eye, hair and anatomy keys rather than a marking ID.</summary>
    public static bool IsKey(string entry)
    {
        return entry is Eyes or Hair or FacialHair or Breasts or Penis or Testicles or Vagina;
    }

    /// <summary>Whether a marking glows: by its ID, or as hair while the hair or facial hair key is on.</summary>
    public static bool Glows(IReadOnlyCollection<string> glow, MarkingPrototype marking)
    {
        if (glow.Count == 0)
            return false;

        return glow.Contains(marking.ID)
            || StillId(marking.ID) is { } still && glow.Contains(still)
            || marking.MarkingCategory == MarkingCategories.Hair && glow.Contains(Hair)
            || marking.MarkingCategory == MarkingCategories.FacialHair && glow.Contains(FacialHair);
    }

    /// <summary>Whether one sprite of a marking glows: with the whole marking, or by the colour it is drawn in.</summary>
    public static bool Glows(IReadOnlyCollection<string> glow, MarkingPrototype marking, int sprite)
    {
        if (glow.Count == 0)
            return false;

        if (Glows(glow, marking))
            return true;

        var color = ColorOf(marking, sprite);
        return glow.Contains(ColorEntry(marking.ID, color))
            || StillId(marking.ID) is { } still && glow.Contains(ColorEntry(still, color));
    }

    /// <summary>For a wagging copy of a marking, the ID of the still one, which is what the player made glow.</summary>
    private static string? StillId(string id)
    {
        return id.EndsWith(WagSuffix, StringComparison.Ordinal) ? id[..^WagSuffix.Length] : null;
    }

    /// <summary>The colour a sprite is drawn in: its own, or that of the sprite it is linked to.</summary>
    private static int ColorOf(MarkingPrototype marking, int sprite)
    {
        if (!marking.IsColorLinked(sprite) || marking.Sprites[sprite] is not SpriteSpecifier.Rsi linked)
            return sprite;

        var parent = marking.ColorLinks![linked.RsiState];
        var index = marking.Sprites.FindIndex(other => other is SpriteSpecifier.Rsi rsi && rsi.RsiState == parent);
        return index >= 0 ? index : sprite;
    }

    /// <summary>The colours of a marking a player picks, by index.</summary>
    public static List<int> OwnColors(MarkingPrototype marking)
    {
        return Enumerable.Range(0, marking.Sprites.Count).Where(i => !marking.IsColorLinked(i)).ToList();
    }

    /// <summary>
    /// The list with one colour of a marking turned on or off. A marking with every colour on is listed by its ID, as
    /// one that was made to glow before colours had switches.
    /// </summary>
    public static List<string> SetColor(IReadOnlyCollection<string> glow, MarkingPrototype marking, int color, bool on)
    {
        var own = OwnColors(marking);
        var lit = own.Where(i => i == color ? on : glow.Contains(marking.ID) || glow.Contains(ColorEntry(marking.ID, i))).ToList();
        var kept = Set(glow, marking.ID, false);
        return lit.Count == own.Count
            ? Set(kept, marking.ID, true)
            : Clean(kept.Concat(lit.Select(i => ColorEntry(marking.ID, i))));
    }

    /// <summary>The list with an entry turned on or off. A marking's own switch replaces those of its colours.</summary>
    public static List<string> Set(IEnumerable<string> glow, string entry, bool on)
    {
        var set = glow.Where(other => !TrySplit(other, out var id, out _) || id != entry).ToHashSet();
        if (on)
            set.Add(entry);
        else
            set.Remove(entry);

        return Clean(set);
    }

    /// <summary>The list as the database stores it.</summary>
    public static string ToStored(IEnumerable<string> glow)
    {
        return string.Join(Separator, Clean(glow));
    }

    public static List<string> FromStored(string? stored)
    {
        return string.IsNullOrEmpty(stored) ? new List<string>() : Clean(stored.Split(Separator));
    }
}
