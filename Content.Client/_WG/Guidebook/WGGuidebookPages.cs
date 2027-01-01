using System.Diagnostics.CodeAnalysis;
using System.IO;
using Content.Client._WG.UploadCache;
using Content.Client.Guidebook.Richtext;
using Content.Shared._WG.Guidebook.Editing;
using Content.Shared.Guidebook;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Reflection;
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
    [Dependency] private IReflectionManager _reflection = default!;
    [Dependency] private WGUploadCacheManager _uploads = default!;

    /// <summary>Where uploaded page text lives, one <c>&lt;EntryId&gt;.md</c> or <c>.xml</c> per entry.</summary>
    public static readonly ResPath UploadRoot = new("/Uploaded/guidebook");

    private readonly Dictionary<string, WGGuidePage> _pages = new();
    private readonly List<ProtoId<GuideEntryPrototype>> _replaced = new();

    /// <summary>Entries whose uploaded text didn't parse; their shipped page is shown until the upload changes.</summary>
    private readonly HashSet<string> _refused = new();

    private HashSet<string>? _tags;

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

    /// <summary>
    /// The uploaded file that would replace an entry's text. It takes the extension of the entry's own page, so it is in
    /// the same format: <c>&lt;EntryId&gt;.md</c> for a Markdown page.
    /// </summary>
    public static ResPath UploadPath(GuideEntry entry)
    {
        return UploadRoot / WGGuideEditRules.UploadName(entry.Id, entry.Text);
    }

    /// <summary>
    /// The page for an entry, read on first use. A newly uploaded file replaces a kept page, unless it doesn't parse:
    /// then the shipped page is kept until the upload changes. An approved edit may come from the web, where no game
    /// client parsed it first.
    /// </summary>
    public WGGuidePage Get(GuideEntry entry)
    {
        var upload = UploadPath(entry);
        var uploaded = _uploads.Read(upload) != null;
        if (!uploaded)
            _refused.Remove(entry.Id);

        var source = uploaded && !_refused.Contains(entry.Id) ? upload : entry.Text;
        if (_pages.TryGetValue(entry.Id, out var kept) && kept.Source == source)
            return kept;

        var page = Read(entry.Id, source, source == upload);
        if (page.Uploaded && !page.Missing && WGGuideMarkupCheck.Check(page.Text, IsTag) is var problem
            && problem != WGGuideMarkupProblem.None)
        {
            // Debug, not a warning: a bad upload is the server's to fix, and the reader sees the shipped page.
            Log.Debug($"The uploaded text of guide page {entry.Id} doesn't parse ({problem}); showing the shipped page.");
            _refused.Add(entry.Id);
            page = Read(entry.Id, entry.Text, false);
        }

        _pages[entry.Id] = page;

        // Told on the next frame: whoever asked may be halfway through building an index from these pages. A refused
        // upload leaves the shipped page in place, which is nothing to tell.
        if (kept != null && kept.Source != page.Source)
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

    /// <summary>Whether a component tag name has a control, as the guidebook parser finds them.</summary>
    public bool IsTag(string name)
    {
        if (_tags == null)
        {
            _tags = new HashSet<string>();
            foreach (var type in _reflection.GetAllChildren<IDocumentTag>())
            {
                _tags.Add(type.Name);
            }
        }

        return _tags.Contains(name);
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
        _refused.Clear();
        Invalidated?.Invoke(null);
    }

    /// <summary>Drops one entry's page, such as after its uploaded file changed.</summary>
    public void Invalidate(ProtoId<GuideEntryPrototype> id)
    {
        _refused.Remove(id);
        if (_pages.Remove(id))
            Invalidated?.Invoke(id);
    }

    private WGGuidePage Read(ProtoId<GuideEntryPrototype> id, ResPath source, bool uploaded)
    {
        try
        {
            using var reader = uploaded && _uploads.Read(source) is { } bytes
                ? new StreamReader(new MemoryStream(bytes, false))
                : _res.ContentFileReadText(source);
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
