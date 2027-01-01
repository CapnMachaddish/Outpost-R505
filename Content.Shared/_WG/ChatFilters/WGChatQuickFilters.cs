using System.Text;

namespace Content.Shared._WG.ChatFilters;

/// <summary>A filter the player switches on with one click; its words come from who they are playing.</summary>
public enum WGChatQuickFilter : byte
{
    /// <summary>The character's whole name.</summary>
    Name,
    FirstName,
    LastName,

    /// <summary>The job title on the character's ID.</summary>
    Job,

    /// <summary>The faction the character belongs to, and its initials.</summary>
    Faction,

    /// <summary>The player company on the character's ID, and its tag.</summary>
    Company,

    /// <summary>The ship the character's ID holds the deed to.</summary>
    Ship,
}

/// <summary>What the client knows about the character being played that a quick filter can use; empty where unknown.</summary>
public readonly record struct WGChatIdentity(
    string Name = "",
    string Job = "",
    string Faction = "",
    string Company = "",
    string CompanyTag = "",
    string Ship = "");

/// <summary>Turns the quick filters a player switched on into the words to look for, for the character they play.</summary>
public static class WGChatQuickFilters
{
    /// <summary>Every quick filter, in the order the list shows them.</summary>
    public static readonly WGChatQuickFilter[] All =
    {
        WGChatQuickFilter.Name,
        WGChatQuickFilter.FirstName,
        WGChatQuickFilter.LastName,
        WGChatQuickFilter.Job,
        WGChatQuickFilter.Faction,
        WGChatQuickFilter.Company,
        WGChatQuickFilter.Ship,
    };

    /// <summary>A word shorter than this is never a term on its own: it would match half the chat.</summary>
    public const int MinTermLength = 2;

    /// <summary>
    /// The words <paramref name="filter"/> looks for with <paramref name="identity"/>; none when the character has
    /// nothing for it, such as a last name for someone called by one word.
    /// </summary>
    public static List<string> Terms(WGChatQuickFilter filter, WGChatIdentity identity)
    {
        var terms = new List<string>();
        switch (filter)
        {
            case WGChatQuickFilter.Name:
                Add(terms, identity.Name);
                break;

            case WGChatQuickFilter.FirstName:
            {
                var parts = NameParts(identity.Name);
                if (parts.Count > 1)
                    Add(terms, parts[0]);
                break;
            }

            case WGChatQuickFilter.LastName:
            {
                var parts = NameParts(identity.Name);
                if (parts.Count > 1)
                    Add(terms, parts[^1]);
                break;
            }

            case WGChatQuickFilter.Job:
                Add(terms, identity.Job);
                break;

            case WGChatQuickFilter.Faction:
                Add(terms, identity.Faction);
                Add(terms, Initials(identity.Faction));
                break;

            case WGChatQuickFilter.Company:
                Add(terms, identity.Company);
                Add(terms, identity.CompanyTag);
                break;

            case WGChatQuickFilter.Ship:
                Add(terms, identity.Ship);
                break;
        }

        return terms;
    }

    /// <summary>The words of every filter in <paramref name="enabled"/> for <paramref name="identity"/>.</summary>
    public static List<string> Terms(IEnumerable<WGChatQuickFilter> enabled, WGChatIdentity identity)
    {
        var terms = new List<string>();
        foreach (var filter in enabled)
        {
            terms.AddRange(Terms(filter, identity));
        }

        return terms;
    }

    // A default identity has nulls where its strings would be.
    private static void Add(List<string> terms, string? term)
    {
        term = term?.Trim() ?? string.Empty;
        if (term.Length >= MinTermLength && !terms.Contains(term))
            terms.Add(term);
    }

    /// <summary>
    /// The words of a name: split at spaces, or at hyphens for a name that is one hyphenated word, as "Eats-The-Food"
    /// is called Eats or Food. Quotes and commas around a word are dropped.
    /// </summary>
    public static List<string> NameParts(string? name)
    {
        var parts = new List<string>();
        var words = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 1 && words[0].Contains('-'))
            words = words[0].Split('-', StringSplitOptions.RemoveEmptyEntries);

        foreach (var word in words)
        {
            var part = word.Trim('"', '\'', ',', '.', '(', ')');
            if (part.Length > 0)
                parts.Add(part);
        }

        return parts;
    }

    /// <summary>
    /// The capital initials of a name of several words, "ASF" for "Astraeus Solar Federation"; empty for one word, or
    /// when fewer than two words start with a capital.
    /// </summary>
    public static string Initials(string? name)
    {
        var words = (name ?? string.Empty).Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2)
            return string.Empty;

        var initials = new StringBuilder();
        foreach (var word in words)
        {
            if (char.IsUpper(word[0]))
                initials.Append(word[0]);
        }

        return initials.Length >= 2 ? initials.ToString() : string.Empty;
    }

    /// <summary>A ship's name without the registry suffix the shipyard adds, "Ambition" for "Ambition NX-432".</summary>
    public static string ShipName(string gridName)
    {
        var name = gridName.Trim();
        var space = name.LastIndexOf(' ');
        if (space <= 0)
            return name;

        var last = name[(space + 1)..];
        var dash = last.IndexOf('-');
        if (dash <= 0 || dash == last.Length - 1)
            return name;

        // Letters, a dash, then digits or letters: a registry, not a word of the name.
        foreach (var character in last)
        {
            if (character != '-' && !char.IsLetterOrDigit(character))
                return name;
        }

        var hasDigit = false;
        foreach (var character in last)
        {
            hasDigit |= char.IsDigit(character);
        }

        return hasDigit ? name[..space].TrimEnd() : name;
    }

    /// <summary>Reads the saved list of switched-on quick filters; names it doesn't know are skipped.</summary>
    public static HashSet<WGChatQuickFilter> Parse(string saved)
    {
        var enabled = new HashSet<WGChatQuickFilter>();
        foreach (var name in saved.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var filter in All)
            {
                if (string.Equals(filter.ToString(), name.Trim(), StringComparison.OrdinalIgnoreCase))
                    enabled.Add(filter);
            }
        }

        return enabled;
    }

    /// <summary>The switched-on quick filters as they are saved, in list order.</summary>
    public static string Format(ICollection<WGChatQuickFilter> enabled)
    {
        var names = new List<string>();
        foreach (var filter in All)
        {
            if (enabled.Contains(filter))
                names.Add(filter.ToString());
        }

        return string.Join(",", names);
    }
}
