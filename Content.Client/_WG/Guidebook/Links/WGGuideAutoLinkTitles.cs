using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.RegularExpressions;

namespace Content.Client._WG.Guidebook.Links;

/// <summary>A guide page title that automatic links may point at. <c>AutoLink</c> false leaves it out.</summary>
public readonly record struct WGGuideAutoLinkTitle(string EntryId, string Title, bool AutoLink = true);

/// <summary>
/// The page titles automatic links look for, compiled into one pattern. Titles shorter than <see cref="MinLength"/>,
/// titles with markup characters in them, opted-out entries and titles two entries share are left out.
/// </summary>
public sealed class WGGuideAutoLinkTitles
{
    /// <summary>The shortest title that gets linked.</summary>
    public const int MinLength = 4;

    private static readonly char[] MarkupChars = { '"', '[', ']', '\\', '<', '>', '\n', '\r' };

    private static readonly Regex Spaces = new(@"\s+");

    private readonly Dictionary<string, string> _targets = new(StringComparer.Ordinal);

    /// <summary>Every linked title, longest first, as whole words in its exact case. Null when there are none.</summary>
    public Regex? Pattern { get; }

    /// <summary>How many titles get linked.</summary>
    public int Count => _targets.Count;

    public WGGuideAutoLinkTitles(IEnumerable<WGGuideAutoLinkTitle> titles)
    {
        var shared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var title in titles)
        {
            if (!title.AutoLink)
                continue;

            var text = Spaces.Replace(title.Title.Trim(), " ");
            if (text.Length < MinLength || text.IndexOfAny(MarkupChars) >= 0)
                continue;

            if (_targets.TryGetValue(text, out var existing))
            {
                if (existing != title.EntryId)
                    shared.Add(text);

                continue;
            }

            _targets[text] = title.EntryId;
        }

        foreach (var text in shared)
        {
            _targets.Remove(text);
        }

        if (_targets.Count == 0)
            return;

        var alternatives = _targets.Keys
            .OrderByDescending(t => t.Length)
            .ThenBy(t => t, StringComparer.Ordinal)
            .Select(t => Regex.Escape(t).Replace("\\ ", "[ \\t]+"));

        Pattern = new Regex(
            string.Concat(@"(?<![\w'-])(?:", string.Join("|", alternatives), @")(?![\w'-])"),
            RegexOptions.CultureInvariant);
    }

    /// <summary>The entry a matched title points at.</summary>
    public bool TryGetTarget(string matched, [NotNullWhen(true)] out string? entryId)
    {
        return _targets.TryGetValue(Spaces.Replace(matched, " "), out entryId);
    }
}
