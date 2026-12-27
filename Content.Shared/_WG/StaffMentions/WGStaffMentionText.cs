using System.Linq;
using System.Text;

namespace Content.Shared._WG.StaffMentions;

/// <summary>One "@name" in a message: where its "@" is, how long it is, and the username it names.</summary>
public readonly record struct WGMention(int Start, int Length, string Name);

/// <summary>
/// A name Tab put in, so the next Tab can swap it for the next match: the text before the name (up to and with the
/// "@"), what followed the typed part, the matches in order and which one is in.
/// </summary>
public sealed record WGMentionCompletion(
    string Head,
    string Tail,
    IReadOnlyList<string> Candidates,
    int Index,
    string Text,
    int Caret);

/// <summary>Finds, removes, marks and completes "@username" pings in chat text.</summary>
public static class WGStaffMentionText
{
    public const char Sign = '@';

    /// <summary>Whether a character can be part of a username: ASCII letters, digits and the underscore.</summary>
    public static bool IsNameChar(char c)
    {
        return c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_';
    }

    /// <summary>
    /// The pings in <paramref name="text"/> that name one of <paramref name="names"/>, whatever the case. An "@" inside
    /// a word, as in an email address, doesn't start one.
    /// </summary>
    public static List<WGMention> Find(string text, IEnumerable<string> names)
    {
        var found = new List<WGMention>();
        if (string.IsNullOrEmpty(text) || !text.Contains(Sign))
            return found;

        var lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
            lookup.TryAdd(name, name);

        if (lookup.Count == 0)
            return found;

        for (var i = 0; i < text.Length; i++)
        {
            if (!StartsPing(text, i))
                continue;

            var end = TokenEnd(text, i + 1);
            if (end > i + 1 && lookup.TryGetValue(text.Substring(i + 1, end - i - 1), out var match))
                found.Add(new WGMention(i, end - i, match));

            i = end - 1;
        }

        return found;
    }

    /// <summary>
    /// <paramref name="text"/> without the pings, and without the spaces and the leading comma or colon they leave
    /// behind. The pings must be in order, as <see cref="Find"/> gives them.
    /// </summary>
    public static string Strip(string text, IReadOnlyList<WGMention> mentions)
    {
        if (mentions.Count == 0)
            return text;

        // Built as strings: the client sandbox refuses StringBuilder's Length setter.
        var result = string.Empty;
        var from = 0;
        foreach (var mention in mentions)
        {
            result = string.Concat(result, text.Substring(from, mention.Start - from));
            from = mention.Start + mention.Length;

            if (string.IsNullOrWhiteSpace(result))
            {
                // A ping that opened the message takes the separator after it: "@ada, hello" is "hello".
                while (from < text.Length && text[from] is ' ' or ',' or ':')
                    from++;
                continue;
            }

            // Otherwise the space before it goes when a space, punctuation or the end follows.
            if (result[^1] == ' ' && (from >= text.Length || text[from] is ' ' or ',' or '.' or '!' or '?' or ';' or ':'))
                result = result[..^1];
        }

        result = string.Concat(result, text.Substring(from));
        return result.Trim();
    }

    /// <summary>
    /// <paramref name="markup"/> with every ping of <paramref name="name"/> in its text wrapped in
    /// <paramref name="open"/> and <paramref name="close"/>. What sits inside a tag's brackets is never text.
    /// </summary>
    public static string Mark(string markup, string name, string open, string close, out bool found)
    {
        found = false;
        if (string.IsNullOrEmpty(markup) || !markup.Contains(Sign))
            return markup;

        var result = new StringBuilder(markup.Length + open.Length + close.Length);
        var inTag = false;
        for (var i = 0; i < markup.Length; i++)
        {
            var c = markup[i];
            if (c == '[' && (i == 0 || markup[i - 1] != '\\'))
                inTag = true;
            else if (c == ']' && inTag)
                inTag = false;

            if (!inTag && StartsPing(markup, i))
            {
                var end = TokenEnd(markup, i + 1);
                if (end - i - 1 == name.Length && string.Compare(markup, i + 1, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    result.Append(open).Append(markup, i, end - i).Append(close);
                    found = true;
                    i = end - 1;
                    continue;
                }
            }

            result.Append(c);
        }

        return found ? result.ToString() : markup;
    }

    /// <summary>
    /// Tab in the chat input: completes the name after an "@" at the caret from <paramref name="names"/>, or swaps
    /// the name the last Tab put in for the next match (the one before it when <paramref name="backward"/>). False
    /// when the caret isn't in a ping, so Tab does what it otherwise does. True with no <paramref name="next"/> when
    /// it is but nothing matches.
    /// </summary>
    public static bool TryComplete(
        string text,
        int caret,
        IEnumerable<string> names,
        WGMentionCompletion? last,
        bool backward,
        out WGMentionCompletion? next)
    {
        next = null;
        caret = Math.Clamp(caret, 0, text.Length);

        if (last != null && last.Text == text && last.Caret == caret && last.Candidates.Count > 0)
        {
            var count = last.Candidates.Count;
            var index = ((last.Index + (backward ? -1 : 1)) % count + count) % count;
            next = Fill(last.Head, last.Tail, last.Candidates, index);
            return true;
        }

        var start = caret;
        while (start > 0 && IsNameChar(text[start - 1]))
            start--;

        if (start == 0 || !StartsPing(text, start - 1))
            return false;

        var partial = text.Substring(start, caret - start);
        var candidates = names
            .Where(n => n.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (candidates.Count == 0)
            return true;

        // The rest of a word the caret sits in is part of the name being replaced.
        var end = TokenEnd(text, caret);
        next = Fill(text[..start], text[end..], candidates, backward ? candidates.Count - 1 : 0);
        return true;
    }

    private static WGMentionCompletion Fill(string head, string tail, IReadOnlyList<string> candidates, int index)
    {
        var name = candidates[index];
        var gap = tail.Length > 0 && char.IsWhiteSpace(tail[0]) ? string.Empty : " ";
        var text = string.Concat(head, name, gap, tail);
        return new WGMentionCompletion(head, tail, candidates, index, text, head.Length + name.Length + gap.Length);
    }

    /// <summary>Whether the "@" at <paramref name="index"/> starts a ping: not inside a word or after another "@".</summary>
    private static bool StartsPing(string text, int index)
    {
        if (text[index] != Sign)
            return false;

        return index == 0 || !IsNameChar(text[index - 1]) && text[index - 1] != Sign;
    }

    private static int TokenEnd(string text, int from)
    {
        var end = from;
        while (end < text.Length && IsNameChar(text[end]))
            end++;

        return end;
    }
}
