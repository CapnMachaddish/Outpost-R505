using System.Linq;
using Content.Shared._WG.Ghost;

namespace Content.Client._WG.Ghost;

/// <summary>What a drop-down of the ghost menu filters by.</summary>
public enum GhostOrbitFilterKind : byte
{
    Faction,
    Status,
    Where,
}

/// <summary>One entry of a drop-down, with how many rows it would leave.</summary>
/// <param name="Key">What tells it apart: a faction's tag, a status or a place.</param>
/// <param name="Name">What it is called in full.</param>
/// <param name="Color">A faction's own colour, or null.</param>
/// <param name="Dimmed">A faction or status that is listed though there is nobody of it to show.</param>
public readonly record struct GhostOrbitOption(string Key, string Name, Color? Color, int Count, bool Picked, bool Dimmed = false);

/// <summary>What narrows the ghost menu: the words in the search box and the drop-downs, which all have to agree.</summary>
public sealed class GhostOrbitFilter
{
    /// <summary>The search in lower case, one word each.</summary>
    public string[] Words = Array.Empty<string>();

    /// <summary>Faction tags, statuses and places to keep. An empty set keeps everything.</summary>
    public readonly HashSet<string> Factions = new();
    public readonly HashSet<GhostOrbitCategory> Statuses = new();
    public readonly HashSet<string> Places = new();

    public bool Searching => Words.Length > 0;

    /// <summary>How many entries of the drop-downs are picked.</summary>
    public int Count => Factions.Count + Statuses.Count + Places.Count;

    public bool Narrowed => Searching || Count > 0;

    public void SetSearch(string text)
    {
        Words = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Lets go of every pick. The search stays.</summary>
    public void Clear()
    {
        Factions.Clear();
        Statuses.Clear();
        Places.Clear();
    }

    /// <summary>The keys picked in a drop-down.</summary>
    public List<string> Picks(GhostOrbitFilterKind kind)
    {
        return kind switch
        {
            GhostOrbitFilterKind.Faction => Factions.ToList(),
            GhostOrbitFilterKind.Status => Statuses.Select(status => status.ToString()).ToList(),
            _ => Places.ToList(),
        };
    }

    /// <summary>Picks an entry of a drop-down, or lets go of it.</summary>
    public void Toggle(GhostOrbitFilterKind kind, string key)
    {
        if (kind == GhostOrbitFilterKind.Status)
        {
            if (Enum.TryParse<GhostOrbitCategory>(key, out var status) && !Statuses.Remove(status))
                Statuses.Add(status);
            return;
        }

        var set = kind == GhostOrbitFilterKind.Faction ? Factions : Places;
        if (!set.Remove(key))
            set.Add(key);
    }

    /// <summary>Whether every word of the search is somewhere in the text.</summary>
    public bool Matches(string haystack)
    {
        foreach (var word in Words)
        {
            if (!haystack.Contains(word, StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether the drop-downs let a target through. Statuses only ask about people, and leave places alone. A ghost or an NPC
    /// is of no faction, and not of the unaligned either.
    /// </summary>
    /// <param name="but">A drop-down to leave out of it, for counting its own entries.</param>
    public bool Allows(GhostOrbitTarget target, string factionTag, string place, GhostOrbitFilterKind? but = null)
    {
        if (but != GhostOrbitFilterKind.Where && Places.Count > 0 && !Places.Contains(place))
            return false;
        if (but != GhostOrbitFilterKind.Faction && Factions.Count > 0
            && (target.Category is GhostOrbitCategory.Ghost or GhostOrbitCategory.Npc || !Factions.Contains(factionTag)))
            return false;
        if (but == GhostOrbitFilterKind.Status || Statuses.Count == 0 || GhostOrbitModel.IsPlace(target))
            return true;

        return GhostOrbitModel.IsPerson(target) && Statuses.Contains(StatusOf(target));
    }

    /// <summary>The status a row shows: a disconnected xenonid is disconnected.</summary>
    public static GhostOrbitCategory StatusOf(GhostOrbitTarget target)
    {
        return target.Disconnected ? GhostOrbitCategory.Disconnected : target.Category;
    }
}
