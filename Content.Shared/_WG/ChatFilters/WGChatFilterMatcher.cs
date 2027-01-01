using System.Linq;
using System.Text.RegularExpressions;
using Robust.Shared.Utility;

namespace Content.Shared._WG.ChatFilters;

/// <summary>
/// Finds a set of words and phrases in chat. A term matches whole words only, whatever their case, so "Ada" is found
/// in "ada?" and not in "Adams". A hit is coloured in the line's markup with a tag that also marks the line, so the
/// chat box can tell a matched line from the others without keeping a list.
/// </summary>
public sealed class WGChatFilterMatcher
{
    /// <summary>The attribute on a hit's colour tag; a line whose markup has it matched a filter.</summary>
    public const string HitAttribute = "wgfilter";

    /// <summary>The longest term taken, in characters.</summary>
    public const int MaxTermLength = 64;

    /// <summary>The most terms taken; a few dozen is plenty, and each one is tried on every chat line.</summary>
    public const int MaxTerms = 64;

    /// <summary>A matcher with no terms, which matches nothing.</summary>
    public static readonly WGChatFilterMatcher None = new(Array.Empty<string>());

    private readonly Regex? _plain;
    private readonly Regex? _markup;

    /// <summary>The terms in use: trimmed, without doubles, longest first.</summary>
    public IReadOnlyList<string> Terms { get; }

    public bool IsEmpty => _plain == null;

    public WGChatFilterMatcher(IEnumerable<string> terms)
    {
        var cleaned = Clean(terms);
        Terms = cleaned;
        if (cleaned.Count == 0)
            return;

        // Player input run on every chat line: one message must never hold the frame.
        var timeout = TimeSpan.FromMilliseconds(50);
        _plain = new Regex(Pattern(cleaned.Select(Regex.Escape)), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, timeout);
        // In markup the words are escaped, and what sits inside a tag's brackets is never text.
        _markup = new Regex(
            Pattern(cleaned.Select(term => Regex.Escape(FormattedMessage.EscapeText(term)))) + @"(?![^\[\]]*\])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            timeout);
    }

    /// <summary>The terms as a matcher takes them: trimmed, one line each, no doubles whatever their case, longest first.</summary>
    public static List<string> Clean(IEnumerable<string> terms)
    {
        var seen = new HashSet<string>();
        var cleaned = new List<string>();
        foreach (var raw in terms)
        {
            var term = raw.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (term.Length == 0 || term.Length > MaxTermLength || !seen.Add(term.ToLowerInvariant()))
                continue;

            cleaned.Add(term);
            if (cleaned.Count == MaxTerms)
                break;
        }

        // The longest first, so "Ada Lovelace" is taken whole before "Ada".
        return cleaned.OrderByDescending(term => term.Length).ToList();
    }

    private static string Pattern(IEnumerable<string> escaped)
    {
        return @"(?<![\p{L}\p{N}])(?:" + string.Join("|", escaped) + @")(?![\p{L}\p{N}])";
    }

    /// <summary>Whether <paramref name="text"/>, plain text, mentions any term.</summary>
    public bool Matches(string text)
    {
        if (_plain == null || string.IsNullOrEmpty(text))
            return false;

        try
        {
            return _plain.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /// <summary>
    /// <paramref name="markup"/> with every term in its text coloured <paramref name="color"/> and marked as a hit.
    /// It comes back unchanged when nothing matches.
    /// </summary>
    public string Highlight(string markup, Color color)
    {
        if (_markup == null || string.IsNullOrEmpty(markup))
            return markup;

        var open = $"[color={color.ToHex()} {HitAttribute}=1]";
        try
        {
            return _markup.Replace(markup, match => $"{open}{match.Value}[/color]");
        }
        catch (RegexMatchTimeoutException)
        {
            return markup;
        }
    }

    /// <summary>Whether a chat line's message carries a hit, as <see cref="Highlight"/> marks one.</summary>
    public static bool IsHit(FormattedMessage message)
    {
        foreach (var node in message.Nodes)
        {
            if (node.Name == "color" && node.Attributes.ContainsKey(HitAttribute))
                return true;
        }

        return false;
    }
}
