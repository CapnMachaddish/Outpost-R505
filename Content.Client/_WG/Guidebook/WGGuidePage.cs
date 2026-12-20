using Content.Shared._WG.Guidebook.Markdown;
using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook;

/// <summary>
/// One guide entry's page as text, and what search, the outline and links read from it. Each part is worked out on
/// first use and kept until <see cref="WGGuidebookPages"/> drops the page.
/// </summary>
public sealed class WGGuidePage
{
    /// <summary>The entry this page belongs to.</summary>
    public readonly ProtoId<GuideEntryPrototype> Id;

    /// <summary>The page's document markup: the stored text, turned into markup first if the page is Markdown.</summary>
    public readonly string Text;

    /// <summary>The page's text as stored in its file.</summary>
    public readonly string Stored;

    /// <summary>The file the text came from.</summary>
    public readonly ResPath Source;

    /// <summary>Whether the text came from an uploaded file under <see cref="WGGuidebookPages.UploadRoot"/>.</summary>
    public readonly bool Uploaded;

    /// <summary>Whether the file could not be read, leaving the text empty.</summary>
    public readonly bool Missing;

    /// <summary>FNV-1a hash of <see cref="Stored"/>; equal text gives an equal hash in every session.</summary>
    public readonly ulong Hash;

    private string? _plain;
    private List<WGGuideHeading>? _headings;
    private List<WGGuideLink>? _links;
    private List<string>? _linkTargets;
    private List<string>? _embeds;

    /// <summary>A page from its stored text; the source's extension says whether the text is Markdown.</summary>
    public WGGuidePage(ProtoId<GuideEntryPrototype> id, string text, ResPath source, bool uploaded = false, bool missing = false)
    {
        Id = id;
        Stored = text;
        Text = WGGuidePageSource.ToMarkup(text, source);
        Source = source;
        Uploaded = uploaded;
        Missing = missing;
        Hash = WGGuidePageText.Hash(text);
    }

    /// <summary>The hash as 16 lowercase hex digits, for storing.</summary>
    public string HashHex => Hash.ToString("x16");

    /// <summary>The words a reader sees, for search. Markup and tags are stripped.</summary>
    public string PlainText => _plain ??= WGGuidePageText.Plain(Text);

    /// <summary>The page's headings in order.</summary>
    public IReadOnlyList<WGGuideHeading> Headings => _headings ??= WGGuidePageText.Headings(Text);

    /// <summary>Every link on the page in order, repeats included.</summary>
    public IReadOnlyList<WGGuideLink> Links => _links ??= WGGuidePageText.Links(Text);

    /// <summary>The entry IDs the page links to, guidebook and lore alike, each once.</summary>
    public IReadOnlyList<string> LinkTargets => _linkTargets ??= DistinctTargets();

    /// <summary>The entity prototype IDs shown in the page's <c>GuideEntityEmbed</c> tags, each once.</summary>
    public IReadOnlyList<string> EmbeddedEntities => _embeds ??= WGGuidePageText.Embeds(Text);

    private List<string> DistinctTargets()
    {
        var targets = new List<string>();
        var seen = new HashSet<string>();
        foreach (var link in Links)
        {
            if (seen.Add(link.Target))
                targets.Add(link.Target);
        }

        return targets;
    }
}
