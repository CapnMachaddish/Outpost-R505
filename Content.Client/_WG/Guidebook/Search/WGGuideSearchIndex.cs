using System.Text;
using Content.Client.Guidebook.Components;
using Content.Shared.Guidebook;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.Search;

/// <summary>Where a search result was found, best first. A result's field is the weakest one any query word needed.</summary>
public enum WGGuideSearchField : byte
{
    Title,
    Heading,
    Keyword,
    Item,
    Body,
}

/// <summary>One guide entry as search sees it: lowercased title, headings, keywords, item names and body text.</summary>
public sealed class WGGuideSearchDoc
{
    public readonly GuideEntry Entry;
    public readonly ProtoId<GuideEntryPrototype> Id;
    public readonly WGGuidePage Page;

    /// <summary>The localized entry name.</summary>
    public readonly string Title;
    public readonly string TitleLower;

    /// <summary>Each heading's plain text, lowercased, in page order.</summary>
    public readonly string[] HeadingLower;

    /// <summary>
    /// Where each heading starts in <see cref="BodyLower"/>, for finding the heading above a body match. Past the end
    /// for every heading when the page's text couldn't be cut at its heading lines.
    /// </summary>
    public readonly int[] HeadingAt;

    public readonly List<string> Keywords;
    public readonly string[] KeywordLower;

    /// <summary>Names of the items the page shows or that point their help at it.</summary>
    public readonly List<string> Items;
    public readonly string[] ItemLower;

    /// <summary>The page's plain text and its lowercase copy, the same length.</summary>
    public readonly string Body;
    public readonly string BodyLower;

    public WGGuideSearchDoc(GuideEntry entry, WGGuidePage page, string title, List<string> keywords, List<string> items)
    {
        Entry = entry;
        Id = new ProtoId<GuideEntryPrototype>(entry.Id);
        Page = page;
        Title = title;
        TitleLower = WGGuideSearchIndex.Lower(title);
        Keywords = keywords;
        KeywordLower = keywords.ConvertAll(k => WGGuideSearchIndex.Lower(k)).ToArray();
        Items = items;
        ItemLower = items.ConvertAll(i => WGGuideSearchIndex.Lower(i)).ToArray();
        Body = page.PlainText;
        BodyLower = WGGuideSearchIndex.Lower(Body);

        var headings = page.Headings;
        HeadingLower = new string[headings.Count];
        HeadingAt = new int[headings.Count];
        for (var i = 0; i < headings.Count; i++)
        {
            HeadingLower[i] = WGGuideSearchIndex.Lower(WGGuidePageText.Plain(headings[i].Text));
        }

        var offsets = WGGuidePageText.HeadingOffsets(page.Text, out var length);
        if (offsets.Count == headings.Count && length == Body.Length)
        {
            offsets.CopyTo(HeadingAt);
            return;
        }

        // The page couldn't be cut at its headings. No heading is placed, so a body match opens the page at its top
        // and never under a heading guessed from where its words show up.
        for (var i = 0; i < HeadingAt.Length; i++)
        {
            HeadingAt[i] = int.MaxValue;
        }
    }

    /// <summary>The index of the last heading that starts at or before a body position, or -1.</summary>
    public int HeadingBefore(int bodyAt)
    {
        var found = -1;
        for (var i = 0; i < HeadingAt.Length && HeadingAt[i] <= bodyAt; i++)
        {
            found = i;
        }

        return found;
    }
}

/// <summary>
/// A search hit. <see cref="Heading"/> is the matched heading's index, or -1; <see cref="Match"/> the keyword or item
/// name that matched; <see cref="BodyAt"/> where the first body match starts, or -1.
/// </summary>
public sealed record WGGuideSearchResult(
    WGGuideSearchDoc Doc,
    WGGuideSearchField Field,
    int Heading,
    string? Match,
    int BodyAt,
    int Rank,
    int Hits);

/// <summary>
/// Full-text search over guide pages. Built once over a set of entries; each query scans every page, which is fast
/// enough for a few hundred pages. Every query word must match somewhere, case ignored.
/// </summary>
public sealed partial class WGGuideSearchIndex
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>Snippet length in characters, around the first body match.</summary>
    public const int SnippetLength = 140;

    private const int HitCap = 50;
    private const string MarkOpen = "[color=#ffd479][bold]";
    private const string MarkClose = "[/bold][/color]";

    private readonly List<WGGuideSearchDoc> _docs = new();
    private Dictionary<string, List<string>>? _helpItems;

    public WGGuideSearchIndex()
    {
        IoCManager.InjectDependencies(this);
    }

    /// <summary>The indexed pages, in the order they were given.</summary>
    public IReadOnlyList<WGGuideSearchDoc> Docs => _docs;

    /// <summary>Whether <see cref="Build"/> has run since the last <see cref="Clear"/>.</summary>
    public bool Built { get; private set; }

    /// <summary>Drops the indexed pages. With <paramref name="items"/>, also the map of item help pages.</summary>
    public void Clear(bool items = false)
    {
        _docs.Clear();
        Built = false;
        if (items)
            _helpItems = null;
    }

    /// <summary>Indexes these entries, replacing what was there.</summary>
    public void Build(IEnumerable<GuideEntry> entries)
    {
        _docs.Clear();
        var pages = _entMan.System<WGGuidebookPages>();
        _helpItems ??= BuildHelpItems();

        foreach (var entry in entries)
        {
            var page = pages.Get(entry);
            var keywords = new List<string>();
            foreach (var keyword in entry.Keywords)
            {
                keywords.Add(_loc.TryGetString(keyword, out var localized) ? localized : keyword);
            }

            var items = new List<string>();
            var seen = new HashSet<string>();
            foreach (var embed in page.EmbeddedEntities)
            {
                if (_proto.TryIndex<EntityPrototype>(embed, out var proto))
                    AddName(items, seen, proto.Name);
            }

            if (_helpItems.TryGetValue(entry.Id, out var helped))
            {
                foreach (var name in helped)
                {
                    AddName(items, seen, name);
                }
            }

            _docs.Add(new WGGuideSearchDoc(entry, page, Loc.GetString(entry.Name), keywords, items));
        }

        Built = true;
    }

    /// <summary>Every page that matches all the query's words, best first.</summary>
    public List<WGGuideSearchResult> Search(string query)
    {
        var results = new List<WGGuideSearchResult>();
        var parts = Lower(query).Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return results;

        var words = Words(query);
        var phrase = string.Join(' ', parts);
        foreach (var doc in _docs)
        {
            if (Match(doc, words, phrase) is { } result)
                results.Add(result);
        }

        results.Sort(Compare);
        return results;
    }

    /// <summary>The anchor to open a result at: its heading, the heading above its first body match, or null.</summary>
    public static string? AnchorFor(WGGuideSearchResult result)
    {
        var headings = result.Doc.Page.Headings;
        var index = result.Field switch
        {
            WGGuideSearchField.Title => -1,
            WGGuideSearchField.Heading => result.Heading,
            _ => result.BodyAt < 0 ? -1 : result.Doc.HeadingBefore(result.BodyAt),
        };

        return index >= 0 && index < headings.Count ? headings[index].Slug : null;
    }

    /// <summary>A query's distinct lowercase words.</summary>
    public static List<string> Words(string query)
    {
        var words = new List<string>();
        foreach (var part in Lower(query).Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!words.Contains(part))
                words.Add(part);
        }

        return words;
    }

    /// <summary>Lowercases one character at a time, so positions in the result match the input.</summary>
    public static string Lower(string text)
    {
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = char.ToLowerInvariant(chars[i]);
        }

        return new string(chars);
    }

    /// <summary>
    /// Markup for about <see cref="SnippetLength"/> characters of the body around <paramref name="at"/> (the start when
    /// negative), with every query word marked. The page text is escaped before any tag is added.
    /// </summary>
    public static string Snippet(WGGuideSearchDoc doc, int at, IReadOnlyList<string> words)
    {
        var body = doc.Body;
        var lower = doc.BodyLower;
        if (body.Length == 0)
            return string.Empty;

        var centre = Math.Clamp(at, 0, body.Length - 1);
        var start = Math.Max(0, centre - SnippetLength / 3);
        if (start > 0)
        {
            var space = body.IndexOf(' ', start);
            if (space >= 0 && space < centre)
                start = space + 1;
        }

        var end = Math.Min(body.Length, start + SnippetLength);
        if (end < body.Length)
        {
            var space = body.LastIndexOf(' ', end - 1);
            if (space > centre)
                end = space;
        }

        var marks = new List<(int Start, int End)>();
        foreach (var word in words)
        {
            if (word.Length == 0)
                continue;

            var found = lower.IndexOf(word, start, StringComparison.Ordinal);
            while (found >= 0 && found + word.Length <= end)
            {
                marks.Add((found, found + word.Length));
                found = lower.IndexOf(word, found + word.Length, StringComparison.Ordinal);
            }
        }

        marks.Sort((a, b) => a.Start.CompareTo(b.Start));

        var builder = new StringBuilder();
        if (start > 0)
            builder.Append("… ");

        var cursor = start;
        foreach (var (markStart, markEnd) in marks)
        {
            if (markEnd <= cursor)
                continue;

            var from = Math.Max(markStart, cursor);
            builder.Append(FormattedMessage.EscapeText(body.Substring(cursor, from - cursor)));
            builder.Append(MarkOpen);
            builder.Append(FormattedMessage.EscapeText(body.Substring(from, markEnd - from)));
            builder.Append(MarkClose);
            cursor = markEnd;
        }

        builder.Append(FormattedMessage.EscapeText(body.Substring(cursor, end - cursor)));
        if (end < body.Length)
            builder.Append(" …");

        return builder.ToString();
    }

    private static WGGuideSearchResult? Match(WGGuideSearchDoc doc, List<string> words, string phrase)
    {
        var field = WGGuideSearchField.Title;
        var heading = -1;
        string? match = null;
        var matchField = WGGuideSearchField.Keyword;

        foreach (var word in words)
        {
            WGGuideSearchField best;
            if (doc.TitleLower.Contains(word, StringComparison.Ordinal))
            {
                best = WGGuideSearchField.Title;
            }
            else if (First(doc.HeadingLower, word) is var h && h >= 0)
            {
                best = WGGuideSearchField.Heading;
                if (heading < 0)
                    heading = h;
            }
            else if (First(doc.KeywordLower, word) is var k && k >= 0)
            {
                best = WGGuideSearchField.Keyword;
                if (match == null)
                {
                    match = doc.Keywords[k];
                    matchField = best;
                }
            }
            else if (First(doc.ItemLower, word) is var n && n >= 0)
            {
                best = WGGuideSearchField.Item;
                if (match == null)
                {
                    match = doc.Items[n];
                    matchField = best;
                }
            }
            else if (doc.BodyLower.Contains(word, StringComparison.Ordinal))
            {
                best = WGGuideSearchField.Body;
            }
            else
            {
                return null;
            }

            if (best > field)
                field = best;
        }

        // A keyword and an item name rank the same; report the first one found.
        if (field is WGGuideSearchField.Keyword or WGGuideSearchField.Item)
            field = matchField;

        var phraseHeading = First(doc.HeadingLower, phrase);
        if (field == WGGuideSearchField.Heading && phraseHeading >= 0)
            heading = phraseHeading;

        var rank = field switch
        {
            WGGuideSearchField.Title => doc.TitleLower == phrase ? 0 : doc.TitleLower.StartsWith(phrase, StringComparison.Ordinal) ? 1 : 2,
            WGGuideSearchField.Heading => phraseHeading >= 0 ? 0 : 1,
            WGGuideSearchField.Keyword or WGGuideSearchField.Item =>
                First(doc.KeywordLower, phrase) >= 0 || First(doc.ItemLower, phrase) >= 0 ? 0 : 1,
            _ => doc.BodyLower.Contains(phrase, StringComparison.Ordinal) ? 0 : 1,
        };

        var bodyAt = doc.BodyLower.IndexOf(phrase, StringComparison.Ordinal);
        if (bodyAt < 0)
        {
            foreach (var word in words)
            {
                var at = doc.BodyLower.IndexOf(word, StringComparison.Ordinal);
                if (at >= 0 && (bodyAt < 0 || at < bodyAt))
                    bodyAt = at;
            }
        }

        var hits = Count(doc.BodyLower, phrase);
        return new WGGuideSearchResult(doc, field, heading, match, bodyAt, rank, hits);
    }

    private static int Compare(WGGuideSearchResult a, WGGuideSearchResult b)
    {
        var order = a.Field == b.Field ? 0 : Tier(a.Field).CompareTo(Tier(b.Field));
        if (order == 0)
            order = a.Rank.CompareTo(b.Rank);
        if (order == 0)
            order = b.Hits.CompareTo(a.Hits);
        if (order == 0)
            order = string.Compare(a.Doc.Title, b.Doc.Title, StringComparison.OrdinalIgnoreCase);
        return order;
    }

    // Keywords and item names share a tier.
    private static int Tier(WGGuideSearchField field)
    {
        return field switch
        {
            WGGuideSearchField.Title => 0,
            WGGuideSearchField.Heading => 1,
            WGGuideSearchField.Keyword or WGGuideSearchField.Item => 2,
            _ => 3,
        };
    }

    private static int First(string[] texts, string word)
    {
        for (var i = 0; i < texts.Length; i++)
        {
            if (texts[i].Contains(word, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private static int Count(string text, string needle)
    {
        var count = 0;
        var at = text.IndexOf(needle, StringComparison.Ordinal);
        while (at >= 0 && count < HitCap)
        {
            count++;
            at = text.IndexOf(needle, at + needle.Length, StringComparison.Ordinal);
        }

        return count;
    }

    private static void AddName(List<string> names, HashSet<string> seen, string name)
    {
        if (name.Length > 0 && seen.Add(Lower(name)))
            names.Add(name);
    }

    /// <summary>Entry ID to the names of the spawnable entity prototypes whose <c>GuideHelp</c> lists it.</summary>
    private Dictionary<string, List<string>> BuildHelpItems()
    {
        var map = new Dictionary<string, List<string>>();
        foreach (var proto in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || proto.HideSpawnMenu)
                continue;

            if (!proto.TryComp<GuideHelpComponent>(out var help, _factory))
                continue;

            foreach (var guide in help.Guides)
            {
                if (!map.TryGetValue(guide.Id, out var names))
                    map[guide.Id] = names = new List<string>();

                if (!names.Contains(proto.Name))
                    names.Add(proto.Name);
            }
        }

        return map;
    }
}
