using System.Diagnostics.CodeAnalysis;
using Content.Shared._WG.Guidebook.Markdown;
using Content.Shared.Guidebook;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook;

/// <summary>
/// Turns guide entries into <see cref="WGGuidePage"/>s and keeps them. An uploaded file at
/// <c>/Uploaded/guidebook/&lt;EntryId&gt;.md</c> (or <c>.xml</c>, the extension of the entry's own page) wins over the
/// entry's own text. Pages are dropped on a guide entry prototype reload and on <see cref="Invalidate()"/>.
/// </summary>
public sealed partial class WGGuidebookPages : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceManager _res = default!;

    /// <summary>Where uploaded page text lives, one <c>&lt;EntryId&gt;.md</c> or <c>.xml</c> per entry.</summary>
    public static readonly ResPath UploadRoot = new("/Uploaded/guidebook");

    private readonly Dictionary<string, WGGuidePage> _pages = new();
    private readonly List<ProtoId<GuideEntryPrototype>> _replaced = new();

    /// <summary>
    /// Raised after pages are dropped: with the entry ID for one page, or null for all of them. Also raised with the
    /// entry ID on the frame after <see cref="Get"/> replaced a kept page with a newly uploaded file.
    /// </summary>
    public event Action<ProtoId<GuideEntryPrototype>?>? Invalidated;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    /// <summary>The uploaded file that would replace the text of an entry whose page is <c>.xml</c>.</summary>
    public static ResPath UploadPath(ProtoId<GuideEntryPrototype> id)
    {
        return UploadRoot / $"{id.Id}.xml";
    }

    /// <summary>
    /// The uploaded file that would replace an entry's text. It takes the extension of the entry's own page, so it is in
    /// the same format: <c>&lt;EntryId&gt;.md</c> for a Markdown page.
    /// </summary>
    public static ResPath UploadPath(GuideEntry entry)
    {
        return WGGuideMarkdown.IsMarkdownPath(entry.Text) ? UploadRoot / $"{entry.Id}.md" : UploadPath(entry.Id);
    }

    /// <summary>The page for an entry, read on first use. A newly uploaded file replaces a kept page.</summary>
    public WGGuidePage Get(GuideEntry entry)
    {
        var upload = UploadPath(entry);
        var uploaded = _res.ContentFileExists(upload);
        var source = uploaded ? upload : entry.Text;

        if (_pages.TryGetValue(entry.Id, out var kept) && kept.Source == source)
            return kept;

        var page = Read(entry.Id, source, uploaded);
        _pages[entry.Id] = page;

        // Told on the next frame: whoever asked may be halfway through building an index from these pages.
        if (kept != null)
            _replaced.Add(entry.Id);

        return page;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_replaced.Count == 0)
            return;

        var replaced = _replaced.ToArray();
        _replaced.Clear();
        foreach (var id in replaced)
        {
            Invalidated?.Invoke(id);
        }
    }

    /// <summary>The page for an entry ID, if it is a guide entry prototype.</summary>
    public bool TryGet(ProtoId<GuideEntryPrototype> id, [NotNullWhen(true)] out WGGuidePage? page)
    {
        page = null;
        if (!_proto.TryIndex(id, out var entry))
            return false;

        page = Get(entry);
        return true;
    }

    /// <summary>Drops every kept page.</summary>
    public void Invalidate()
    {
        _pages.Clear();
        Invalidated?.Invoke(null);
    }

    /// <summary>Drops one entry's page, such as after its uploaded file changed.</summary>
    public void Invalidate(ProtoId<GuideEntryPrototype> id)
    {
        if (_pages.Remove(id))
            Invalidated?.Invoke(id);
    }

    private WGGuidePage Read(ProtoId<GuideEntryPrototype> id, ResPath source, bool uploaded)
    {
        try
        {
            using var reader = _res.ContentFileReadText(source);
            return new WGGuidePage(id, reader.ReadToEnd(), source, uploaded);
        }
        catch (Exception e)
        {
            Log.Warning($"Couldn't read guide page {id} from {source}: {e.Message}");
            return new WGGuidePage(id, string.Empty, source, uploaded, missing: true);
        }
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<GuideEntryPrototype>())
            Invalidate();
    }
}
