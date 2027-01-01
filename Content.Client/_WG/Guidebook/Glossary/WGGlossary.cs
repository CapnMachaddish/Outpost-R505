using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Content.Client._WG.Guidebook.Glossary;

/// <summary>A glossary term: the names it goes by, the first being its title, and its plain definition.</summary>
public sealed record WGGlossaryTerm(string Key, IReadOnlyList<string> Names, string Definition);

/// <summary>
/// Reads the glossary page into terms. Each term is a line <c>- [bold]Term / Other name[/bold]: definition</c>;
/// everything else on the page is ignored.
/// </summary>
public static class WGGlossary
{
    /// <summary>The guide entry holding the glossary.</summary>
    public const string EntryId = "WGGlossary";

    private static readonly Regex TermLine = new(
        @"^[ \t]*-?[ \t]*\[bold\]([^\[\]\r\n]+)\[/bold\][ \t]*:[ \t]*([^\r\n]+?)[ \t]*\r?$",
        RegexOptions.Multiline);

    private static readonly Regex Spaces = new(@"\s+");

    // Swapped whole, never edited, so clients in one test process can read it while another sets it.
    private static Dictionary<string, WGGlossaryTerm> _byKey = new();

    /// <summary>The terms on a glossary page, in page order. Names split on <c>/</c>; empty names and definitions are dropped.</summary>
    public static List<WGGlossaryTerm> Parse(string text)
    {
        var terms = new List<WGGlossaryTerm>();
        var keys = new HashSet<string>();
        foreach (Match match in TermLine.Matches(WGGuidePageText.StripComments(text)))
        {
            var names = new List<string>();
            foreach (var part in match.Groups[1].Value.Split('/'))
            {
                var name = Spaces.Replace(part, " ").Trim();
                if (name.Length > 0 && name.IndexOf('"') < 0 && !names.Contains(name))
                    names.Add(name);
            }

            var definition = WGGuidePageText.Plain(match.Groups[2].Value);
            if (names.Count == 0 || definition.Length == 0)
                continue;

            var key = names[0].ToLowerInvariant();
            if (keys.Add(key))
                terms.Add(new WGGlossaryTerm(key, names, definition));
        }

        return terms;
    }

    /// <summary>Makes these the terms <see cref="TryGetTerm"/> answers from, as the hover tag reads them.</summary>
    public static void SetTerms(IEnumerable<WGGlossaryTerm> terms)
    {
        var byKey = new Dictionary<string, WGGlossaryTerm>();
        foreach (var term in terms)
        {
            byKey[term.Key] = term;
        }

        _byKey = byKey;
    }

    /// <summary>The term with this key, from the last <see cref="SetTerms"/>.</summary>
    public static bool TryGetTerm(string key, [NotNullWhen(true)] out WGGlossaryTerm? term)
    {
        return _byKey.TryGetValue(key, out term);
    }
}
