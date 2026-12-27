using System.Linq;
using System.Text.RegularExpressions;
using Content.Client._WG.Guidebook.Links;

namespace Content.Client._WG.Guidebook.Glossary;

/// <summary>
/// Marks the first use of each glossary term on a page with <c>[wgterm="word" key="term"/]</c>. Only plain text is
/// touched: markup tags, the text of links and headings, escapes, comments and XML tags and their attributes are left as
/// they are.
/// </summary>
public static class WGGlossaryFilter
{
    private static readonly Regex Spaces = new(@"\s+");

    private static readonly Regex MarkedTerm = new(
        string.Concat(@"^\[\s*", WGTermTag.TagName, "\\b[^\\]]*?\\bkey\\s*=\\s*\"([^\"]*)\""),
        RegexOptions.IgnoreCase);

    // One reference, swapped whole, so clients in one test process never see half of another's cache.
    private static Compiled? _compiled;

    private sealed record Compiled(IReadOnlyList<WGGlossaryTerm> Terms, Regex Pattern, Dictionary<string, string> Keys);

    /// <summary>The markup with the first use of each term marked. Terms already marked keep their first use.</summary>
    public static string Apply(string markup, IReadOnlyList<WGGlossaryTerm> terms)
    {
        if (terms.Count == 0 || markup.Length == 0)
            return markup;

        var pattern = Pattern(terms, out var keys);
        var used = new HashSet<string>();
        return WGGuideMarkupScan.RewritePlain(
            markup,
            plain => Mark(plain, pattern, keys, used),
            (start, length) =>
            {
                // A term the page marked itself counts as its first use.
                var marked = MarkedTerm.Match(markup, start, length);
                if (marked.Success)
                    used.Add(marked.Groups[1].Value);
            });
    }

    private static string Mark(string plain, Regex pattern, Dictionary<string, string> keys, HashSet<string> used)
    {
        return pattern.Replace(plain, match =>
        {
            var word = match.Groups["t"].Value;
            if (!keys.TryGetValue(Spaces.Replace(word, " ").ToLowerInvariant(), out var key) || !used.Add(key))
                return match.Value;

            return string.Concat(new[] { "[", WGTermTag.TagName, "=\"", match.Value, "\" key=\"", key, "\"/]" });
        });
    }

    /// <summary>
    /// One pattern for every name, longest first, matched as whole words with an optional plural <c>s</c>. Names written
    /// in capitals, such as <c>FTL</c>, match only in capitals; the rest ignore case.
    /// </summary>
    private static Regex Pattern(IReadOnlyList<WGGlossaryTerm> terms, out Dictionary<string, string> keys)
    {
        if (_compiled is { } compiled && ReferenceEquals(compiled.Terms, terms))
        {
            keys = compiled.Keys;
            return compiled.Pattern;
        }

        keys = new Dictionary<string, string>();
        foreach (var term in terms)
        {
            foreach (var name in term.Names)
            {
                keys.TryAdd(name.ToLowerInvariant(), term.Key);
            }
        }

        var names = terms.SelectMany(t => t.Names).Distinct().OrderByDescending(n => n.Length).ThenBy(n => n, StringComparer.Ordinal);
        var alternatives = new List<string>();
        foreach (var name in names)
        {
            var escaped = Regex.Escape(name).Replace("\\ ", "[ \\t]+");
            alternatives.Add(IsAcronym(name) ? string.Concat("(?-i:", escaped, ")") : escaped);
        }

        var pattern = new Regex(
            string.Concat(@"(?<![\w'])(?<t>", string.Join("|", alternatives), @")(?:s)?(?![\w'])"),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        _compiled = new Compiled(terms, pattern, keys);
        return pattern;
    }

    private static bool IsAcronym(string name)
    {
        var letters = 0;
        foreach (var c in name)
        {
            if (char.IsLower(c))
                return false;

            if (char.IsLetter(c))
                letters++;
        }

        return letters > 0;
    }
}
