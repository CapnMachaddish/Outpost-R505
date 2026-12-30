using System.Linq;
using Content.Shared._WG.CustomItems;
using Content.Shared.Preferences.Loadouts;

namespace Content.Server._WG.CustomItems;

/// <summary>
/// Keeps an item's custom name and description in the loadout row's colour column, as entries after the colours. The
/// column's colour reader skips whatever isn't a hex colour, so a build without this module still loads the row.
/// </summary>
public static class WGCustomItemStorage
{
    private const char Separator = ',';
    private const string NameKey = "name=";
    private const string DescriptionKey = "description=";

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

    private static string? Read(string? stored, string key)
    {
        // The separator is escaped inside an entry, so splitting never cuts one.
        var entry = stored?.Split(Separator).FirstOrDefault(e => e.StartsWith(key, StringComparison.Ordinal));
        return entry == null ? null : Uri.UnescapeDataString(entry[key.Length..]);
    }
}
