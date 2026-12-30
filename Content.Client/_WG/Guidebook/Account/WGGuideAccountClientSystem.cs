using System.Linq;
using Content.Client._WG.LoreBook;
using Content.Shared._WG.Guidebook.Account;
using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Guidebook.Account;

/// <summary>
/// Holds the local player's guidebook data as the server sent it, applies the player's changes to it at once and sends
/// them on, and works out which pages are New or Updated. Page hashes are read a few pages per frame and kept until
/// <see cref="WGGuidebookPages.Invalidated"/>.
/// </summary>
public sealed partial class WGGuideAccountClientSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGGuidebookPages _pages = default!;
    [Dependency] private WGLoreBookSystem _lore = default!;

    /// <summary>How many page hashes are read per frame.</summary>
    public const int HashesPerFrame = 16;

    /// <summary>How long read pages wait to be sent together.</summary>
    public static readonly TimeSpan ReadSendDelay = TimeSpan.FromSeconds(2);

    private readonly Dictionary<string, string> _hashes = new();
    private readonly Queue<string> _scan = new();
    private readonly HashSet<string> _scanQueued = new();
    private readonly Dictionary<string, string> _outgoing = new();
    private readonly HashSet<string> _resolved = new();
    private TimeSpan _sendAt;
    private bool _scanWanted;
    private ReadAll _readAll;

    private enum ReadAll : byte
    {
        None,

        /// <summary>Record every page not read yet, for a new account.</summary>
        Seed,

        /// <summary>Record every page at its hash now.</summary>
        All,
    }

    /// <summary>The player's data, or null until the server has sent it.</summary>
    public WGGuideAccountData? Data { get; private set; }

    /// <summary>Whether the server has sent the player's data.</summary>
    public bool HasState => Data != null;

    /// <summary>Raised after the server sent the player's data.</summary>
    public event Action? StateChanged;

    /// <summary>Raised after the favourites changed.</summary>
    public event Action? FavoritesChanged;

    /// <summary>
    /// Raised after pages' marks may have changed: the entry IDs, or null for every page. Raised at most once per frame
    /// while hashes are read.
    /// </summary>
    public event Action<IReadOnlyCollection<string>?>? MarksChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGuideAccountStateEvent>(OnState);
        _pages.Invalidated += OnPagesInvalidated;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _pages.Invalidated -= OnPagesInvalidated;
    }

    /// <summary>Asks the server for the player's data.</summary>
    public void Request()
    {
        RaiseNetworkEvent(new WGGuideAccountRequestEvent());
    }

    /// <summary>Whether an entry is a guidebook page that gets marks: a guide entry that isn't lore.</summary>
    public bool IsBookEntry(string id)
    {
        return _proto.HasIndex<GuideEntryPrototype>(id) && !_lore.IsLore(id);
    }

    public bool IsFavorite(string id)
    {
        return Data?.IsFavorite(id) ?? false;
    }

    /// <summary>Adds a page to the favourites or takes it out. False when there is no data yet or nothing changed.</summary>
    public bool ToggleFavorite(string id)
    {
        if (Data is not { } data)
            return false;

        var add = !data.IsFavorite(id);
        var changed = add ? data.AddFavorite(id, IsEntry) : data.RemoveFavorite(id);
        if (!changed)
            return false;

        RaiseNetworkEvent(new WGGuideFavoriteEvent { Entry = id, Add = add });
        FavoritesChanged?.Invoke();
        return true;
    }

    /// <summary>Moves a favourite to an index in the list. False when there is no data yet or nothing moved.</summary>
    public bool MoveFavorite(string id, int index)
    {
        if (Data is not { } data || !data.MoveFavorite(id, index))
            return false;

        RaiseNetworkEvent(new WGGuideFavoriteOrderEvent { Order = new List<string>(data.Favorites) });
        FavoritesChanged?.Invoke();
        return true;
    }

    /// <summary>Records a page as read at a hash; it is sent with others shortly. False when nothing changed.</summary>
    public bool MarkRead(string id, string hash)
    {
        if (Data is not { } data || !data.MarkRead(id, hash, IsEntry))
            return false;

        _hashes[id] = data.Read[id];
        Queue(id, data.Read[id]);
        MarksChanged?.Invoke(new[] { id });
        return true;
    }

    /// <summary>Marks every page read at its text now. Pages not hashed yet are read over the next frames first.</summary>
    public void MarkAllRead()
    {
        if (Data == null)
            return;

        _readAll = ReadAll.All;
        EnsureScan();
    }

    /// <summary>Sends the read pages waiting to go now.</summary>
    public void FlushReads()
    {
        if (_outgoing.Count == 0)
            return;

        RaiseNetworkEvent(new WGGuideReadEvent { Pages = new Dictionary<string, string>(_outgoing) });
        _outgoing.Clear();
    }

    /// <summary>
    /// A page's mark. None until the data has come and the page's hash has been read; a page asked about is queued to
    /// be read, and <see cref="MarksChanged"/> follows.
    /// </summary>
    public WGGuideMark MarkFor(string id)
    {
        if (Data is not { Seeded: true } data)
            return WGGuideMark.None;

        if (_hashes.TryGetValue(id, out var hash))
            return data.MarkFor(id, hash);

        Enqueue(id);
        return WGGuideMark.None;
    }

    /// <summary>The pages hashed so far that are New or Updated.</summary>
    public IEnumerable<(string Id, WGGuideMark Mark)> Marked()
    {
        if (Data is not { Seeded: true } data)
            yield break;

        foreach (var (id, hash) in _hashes)
        {
            var mark = data.MarkFor(id, hash);
            if (mark != WGGuideMark.None)
                yield return (id, mark);
        }
    }

    /// <summary>Queues every page whose hash isn't known yet, so marks fill in for the whole book over the next frames.</summary>
    public void EnsureScan()
    {
        _scanWanted = true;
        foreach (var proto in _proto.EnumeratePrototypes<GuideEntryPrototype>())
        {
            Enqueue(proto.ID);
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_outgoing.Count > 0 && _timing.RealTime >= _sendAt)
            FlushReads();

        for (var i = 0; i < HashesPerFrame && _scan.TryDequeue(out var id); i++)
        {
            _scanQueued.Remove(id);
            if (_hashes.ContainsKey(id) || !_pages.TryGet(id, out var page))
                continue;

            _hashes[id] = page.HashHex;
            _resolved.Add(id);
        }

        if (_scan.Count == 0 && _readAll != ReadAll.None)
            FinishReadAll();

        if (_resolved.Count == 0)
            return;

        var resolved = _resolved.ToArray();
        _resolved.Clear();
        MarksChanged?.Invoke(resolved);
    }

    private bool IsEntry(string id)
    {
        return _proto.HasIndex<GuideEntryPrototype>(id);
    }

    private void Enqueue(string id)
    {
        if (!_hashes.ContainsKey(id) && IsBookEntry(id) && _scanQueued.Add(id))
            _scan.Enqueue(id);
    }

    private void Queue(string id, string hash)
    {
        if (_outgoing.Count == 0)
            _sendAt = _timing.RealTime + ReadSendDelay;

        _outgoing[id] = hash;
    }

    /// <summary>Every page is hashed: records them read as the pending mark-all asked, and sends it as one change.</summary>
    private void FinishReadAll()
    {
        var mode = _readAll;
        _readAll = ReadAll.None;
        if (Data is not { } data)
            return;

        var pages = new Dictionary<string, string>();
        foreach (var (id, hash) in _hashes)
        {
            if (mode == ReadAll.Seed && data.Read.ContainsKey(id))
                continue;

            if (data.MarkRead(id, hash, IsEntry))
            {
                pages[id] = hash;
                _outgoing.Remove(id);
            }
        }

        data.Seeded = true;
        RaiseNetworkEvent(new WGGuideReadEvent { Pages = pages, All = true });
        _resolved.Clear();
        MarksChanged?.Invoke(null);
    }

    private void OnState(WGGuideAccountStateEvent ev)
    {
        var data = new WGGuideAccountData
        {
            Favorites = new List<string>(ev.Favorites),
            Read = new Dictionary<string, string>(ev.Read),
            Seeded = ev.Seeded,
            LicenseAgreed = ev.LicenseAgreed,
        };

        // Reads not sent yet still count.
        foreach (var (id, hash) in _outgoing)
        {
            data.Read[id] = hash;
        }

        Data = data;
        if (!data.Seeded && _readAll == ReadAll.None)
            _readAll = ReadAll.Seed;

        if (!data.Seeded || _scanWanted)
            EnsureScan();

        StateChanged?.Invoke();
        FavoritesChanged?.Invoke();
        MarksChanged?.Invoke(null);
    }

    private void OnPagesInvalidated(ProtoId<GuideEntryPrototype>? id)
    {
        if (id is { } one)
        {
            _hashes.Remove(one.Id);
            if (_scanWanted)
                Enqueue(one.Id);

            MarksChanged?.Invoke(new[] { one.Id });
            return;
        }

        _hashes.Clear();
        if (_scanWanted)
            EnsureScan();

        MarksChanged?.Invoke(null);
    }
}
