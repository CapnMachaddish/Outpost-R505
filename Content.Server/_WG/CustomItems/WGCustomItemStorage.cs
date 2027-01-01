using System.Linq;
using Content.Shared._WG.CustomItems;
using Content.Shared.Preferences.Loadouts;

namespace Content.Server._WG.CustomItems;

/// <summary>
/// Keeps the custom names and descriptions of an item and of those inside it in the loadout row's colour column, as entries after the colours. The
/// column's colour reader skips whatever isn't a hex colour, so a build without this module still loads the row.
/// </summary>
public static class WGCustomItemStorage
{
    private const char Separator = ',';
    private const string NameKey = "name=";
    private const string DescriptionKey = "description=";
    private const string NestedNameKey = "name.";
    private const string NestedDescriptionKey = "description.";

    /// <summary>The column's text: the colours as saved, then what the player wrote.</summary>
    public static string Add(string colors, Loadout loadout)
    {
        var entries = new List<string>();
        if (colors.Length > 0)
            entries.Add(colors);
        if (!string.IsNullOrEmpty(loadout.WGCustomName))
            entries.Add(NameKey + Uri.EscapeDataString(loadout.WGCustomName));
        if (!string.IsNullOrEmpty(loadout.WGCustomDescription))
            entries.Add(DescriptionKey + Uri.EscapeDataString(loadout.WGCustomDescription));

        foreach (var nested in loadout.WGNestedText ?? new List<WGNestedItemText>())
        {
            var item = Uri.EscapeDataString(nested.Item.Id);
            if (!string.IsNullOrEmpty(nested.Name))
                entries.Add($"{NestedNameKey}{item}={Uri.EscapeDataString(nested.Name)}");
            if (!string.IsNullOrEmpty(nested.Description))
                entries.Add($"{NestedDescriptionKey}{item}={Uri.EscapeDataString(nested.Description)}");
        }

        return string.Join(Separator, entries);
    }

    /// <summary>The custom name in the column, or null.</summary>
    public static string? Name(string? stored)
    {
        return WGCustomItemRules.Clean(Read(stored, NameKey), WGCustomItemRules.MaxNameLength);
    }

    /// <summary>The custom description in the column, or null.</summary>
    public static string? Description(string? stored)
    {
        return WGCustomItemRules.Clean(Read(stored, DescriptionKey), WGCustomItemRules.MaxDescriptionLength);
    }

    /// <summary>What the column holds for the items inside the loadout's item, or null.</summary>
    public static List<WGNestedItemText>? Nested(string? stored)
    {
        var texts = new List<WGNestedItemText>();
        foreach (var entry in stored?.Split(Separator) ?? Array.Empty<string>())
        {
            var isName = entry.StartsWith(NestedNameKey, StringComparison.Ordinal);
            if (!isName && !entry.StartsWith(NestedDescriptionKey, StringComparison.Ordinal))
                continue;

            var start = (isName ? NestedNameKey : NestedDescriptionKey).Length;
            var equals = entry.IndexOf('=');
            if (equals <= start)
                continue;

            var item = Uri.UnescapeDataString(entry[start..equals]);
            var text = WGCustomItemRules.Clean(Uri.UnescapeDataString(entry[(equals + 1)..]),
                isName ? WGCustomItemRules.MaxNameLength : WGCustomItemRules.MaxDescriptionLength);
            if (text == null)
                continue;

            var nested = texts.Find(t => t.Item.Id == item);
            if (nested == null)
            {
                nested = new WGNestedItemText { Item = item };
                texts.Add(nested);
            }

            if (isName)
                nested.Name = text;
            else
                nested.Description = text;
        }

        return texts.Count == 0 ? null : texts;
    }

    private static string? Read(string? stored, string key)
    {
        // The separator is escaped inside an entry, so splitting never cuts one.
        var entry = stored?.Split(Separator).FirstOrDefault(e => e.StartsWith(key, StringComparison.Ordinal));
        return entry == null ? null : Uri.UnescapeDataString(entry[key.Length..]);
    }
}
