using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Content.Server._WG.CaseFiles;

/// <summary>Turns case file entries into evidence text a player may read.</summary>
public static class WGCaseFileText
{
    /// <summary>How long one pasted ahelp line may get before the rest goes in the next.</summary>
    public const int ChunkLength = 1500;

    /// <summary>The details a log adds after an entity's name: "(12/n34, MobHuman, username)", with D when deleted.</summary>
    private static readonly Regex EntityDetails = new(@"\s*\(\d+/n\d+[^()]*\)D?", RegexOptions.Compiled);

    /// <summary>A deleted entity with no name left: "12/n34D".</summary>
    private static readonly Regex DeletedEntity = new(@"\b\d+/n\d+D\b", RegexOptions.Compiled);

    /// <summary>
    /// Takes account names out of a log line: the details logs put after entity names (ids, prototype and username)
    /// go, and any other mention of a listed username becomes <paramref name="hidden"/>. Character names stay, and
    /// so does <paramref name="keep"/>, the username of the player the evidence is for.
    /// </summary>
    public static string Sanitize(string text, IEnumerable<string> usernames, string? keep, string hidden, string deleted)
    {
        var result = EntityDetails.Replace(text, string.Empty);
        result = DeletedEntity.Replace(result, deleted);

        // Longest first, so a name that contains another is replaced whole.
        foreach (var name in usernames.Where(n => n.Length >= 3).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length))
        {
            if (keep != null && string.Equals(name, keep, StringComparison.OrdinalIgnoreCase))
                continue;

#pragma warning disable RA0026 // Each name is its own pattern, so there is none to keep.
            result = Regex.Replace(result, $@"(?<![\w]){Regex.Escape(name)}(?![\w])", hidden, RegexOptions.IgnoreCase);
#pragma warning restore RA0026
        }

        return result;
    }

    /// <summary>
    /// Splits evidence lines into ahelp messages no longer than <see cref="ChunkLength"/> each. A line too long for
    /// one message is split across several, so nothing is cut.
    /// </summary>
    public static List<string> Chunk(string header, IEnumerable<string> lines)
    {
        var chunks = new List<string>();
        var current = new StringBuilder(header);
        foreach (var line in lines.SelectMany(Pieces))
        {
            if (current.Length > 0 && current.Length + 1 + line.Length > ChunkLength)
            {
                chunks.Add(current.ToString());
                current.Clear();
            }

            if (current.Length > 0)
                current.Append('\n');
            current.Append(line);
        }

        if (current.Length > 0)
            chunks.Add(current.ToString());
        return chunks;
    }

    /// <summary>A line in pieces of at most <see cref="ChunkLength"/>, broken at a space where there is one.</summary>
    private static IEnumerable<string> Pieces(string line)
    {
        while (line.Length > ChunkLength)
        {
            var cut = line.LastIndexOf(' ', ChunkLength - 1, ChunkLength / 2);
            if (cut <= 0)
                cut = ChunkLength;

            yield return line[..cut];
            line = line[cut..].TrimStart();
        }

        yield return line;
    }
}
