using System.IO;
using Content.Client._WG.UploadCache;
using Content.Client.Administration.Managers;
using Content.Shared._WG.Guidebook.Editing;
using Content.Shared.Administration;
using Content.Shared.Guidebook;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.Editing;

/// <summary>
/// The client's side of suggested page edits: asks the server for the player's status, contributors and review data,
/// keeps what comes back, and drops a page from <see cref="WGGuidebookPages"/> once a new uploaded copy of it is here.
/// </summary>
public sealed partial class WGGuideEditClientSystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceManager _res = default!;
    [Dependency] private WGGuidebookPages _pages = default!;
    [Dependency] private WGUploadCacheManager _uploads = default!;

    /// <summary>How long a changed page waits for its new uploaded copy before it is dropped anyway, in seconds.</summary>
    public const float ChangeWaitSeconds = 60f;

    private const float PollSeconds = 0.5f;

    private readonly Dictionary<string, WGGuideEditContributorsEvent> _contributors = new();
    private readonly HashSet<string> _asked = new();
    private readonly Dictionary<string, (string? Hash, float Left)> _changes = new();
    private HashSet<string>? _locks;
    private float _poll;

    /// <summary>The last status the server sent, or null before the first.</summary>
    public WGGuideEditStatusEvent? Status { get; private set; }

    /// <summary>Pending and stale suggestions, for reviewers.</summary>
    public int ReviewPending { get; private set; }

    /// <summary>Set once the player agreed to the license this session, before the server's status says so.</summary>
    public bool AgreedThisSession { get; set; }

    public event Action? StatusChanged;
    public event Action? ReviewCountChanged;
    public event Action<string>? ContributorsChanged;
    public event Action<WGGuideEditDraftEvent>? DraftReceived;
    public event Action<WGGuideEditResultEvent>? SubmitResult;
    public event Action<WGGuideReviewListEvent>? ReviewListReceived;
    public event Action<WGGuideReviewRevisionEvent>? ReviewRevisionReceived;
    public event Action<WGGuideReviewResultEvent>? ReviewResult;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGuideEditStatusEvent>(OnStatus);
        SubscribeNetworkEvent<WGGuideEditDraftEvent>(ev => DraftReceived?.Invoke(ev));
        SubscribeNetworkEvent<WGGuideEditResultEvent>(OnResult);
        SubscribeNetworkEvent<WGGuideEditContributorsEvent>(OnContributors);
        SubscribeNetworkEvent<WGGuideEditPageChangedEvent>(OnPageChanged);
        SubscribeNetworkEvent<WGGuideReviewListEvent>(ev => ReviewListReceived?.Invoke(ev));
        SubscribeNetworkEvent<WGGuideReviewRevisionEvent>(ev => ReviewRevisionReceived?.Invoke(ev));
        SubscribeNetworkEvent<WGGuideReviewResultEvent>(ev => ReviewResult?.Invoke(ev));
        SubscribeNetworkEvent<WGGuideReviewCountEvent>(OnReviewCount);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        _admin.AdminStatusUpdated += OnAdminStatusUpdated;
    }

    public override void Shutdown()
    {
        _admin.AdminStatusUpdated -= OnAdminStatusUpdated;
        base.Shutdown();
    }

    /// <summary>Whether the local player holds the guidebook review flag.</summary>
    public bool IsReviewer => _admin.HasFlag(AdminFlags.Guidebook);

    /// <summary>Whether edits to this entry are refused: lore and rule pages.</summary>
    public bool IsLocked(string page)
    {
        _locks ??= WGGuideEditLocks.Build(_proto);
        return _locks.Contains(page);
    }

    /// <summary>Whether the player still has to agree to the license before sending.</summary>
    public bool NeedsAgreement => !AgreedThisSession && Status is not { LicenseAgreed: true };

    /// <summary>Asks the server for the player's edit status.</summary>
    public void RequestStatus()
    {
        RaiseNetworkEvent(new WGGuideEditStatusRequestEvent());
    }

    /// <summary>The contributors to a page if known; asks the server once otherwise.</summary>
    public WGGuideEditContributorsEvent? Contributors(string page)
    {
        if (_contributors.TryGetValue(page, out var known))
            return known;

        if (_asked.Add(page))
            RaiseNetworkEvent(new WGGuideEditContributorsRequestEvent { Page = page });

        return null;
    }

    /// <summary>Asks for the player's own pending suggestion for a page.</summary>
    public void RequestDraft(string page)
    {
        RaiseNetworkEvent(new WGGuideEditDraftRequestEvent { Page = page });
    }

    /// <summary>Sends a suggestion.</summary>
    public void Submit(string page, string text, string summary, bool agreed)
    {
        RaiseNetworkEvent(new WGGuideEditSubmitEvent
        {
            Page = page,
            Text = text,
            Summary = summary,
            ShippedHash = ShippedHash(page) ?? string.Empty,
            Agreed = agreed,
        });
    }

    public void RequestReviewList()
    {
        RaiseNetworkEvent(new WGGuideReviewListRequestEvent());
    }

    public void RequestReview(int id, string page)
    {
        RaiseNetworkEvent(new WGGuideReviewOpenRequestEvent { Id = id, ShippedHash = ShippedHash(page) ?? string.Empty });
    }

    public void Decide(int id, bool approve, string note)
    {
        RaiseNetworkEvent(new WGGuideReviewDecideEvent { Id = id, Approve = approve, Note = note });
    }

    /// <summary>The content hash of this client's shipped copy of a page, or null when it can't be read.</summary>
    public string? ShippedHash(string page)
    {
        if (!_proto.TryIndex<GuideEntryPrototype>(page, out var entry) || !_res.TryContentFileRead(entry.Text, out var stream))
            return null;

        using var reader = new StreamReader(stream);
        return WGGuideTextHash.ContentHash(reader.ReadToEnd());
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_changes.Count == 0)
            return;

        _poll += frameTime;
        if (_poll < PollSeconds)
            return;

        var elapsed = _poll;
        _poll = 0;
        foreach (var (page, (hash, left)) in new List<KeyValuePair<string, (string?, float)>>(_changes))
        {
            var remaining = left - elapsed;
            if (!Arrived(page, hash) && remaining > 0)
            {
                _changes[page] = (hash, remaining);
                continue;
            }

            _changes.Remove(page);
            _pages.Invalidate(page);
        }
    }

    /// <summary>
    /// Whether the uploaded copy of a page is what the server said: gone for null, or text with that hash. It is read
    /// where <see cref="WGGuidebookPages"/> reads it, in the format of the entry's own page.
    /// </summary>
    private bool Arrived(string page, string? hash)
    {
        if (!_proto.TryIndex<GuideEntryPrototype>(page, out var entry))
            return true;

        var path = WGGuidebookPages.UploadPath(entry);
        if (_uploads.Read(path) is not { } text)
            return hash == null;

        if (hash == null)
            return false;

        using var reader = new StreamReader(new MemoryStream(text, false));
        return WGGuideTextHash.ContentHash(reader.ReadToEnd()) == hash;
    }

    private void OnStatus(WGGuideEditStatusEvent ev)
    {
        Status = ev;
        if (ev.Reviewer)
            SetReviewPending(ev.Pending);

        StatusChanged?.Invoke();

        if (ev.CheckPages.Count == 0)
            return;

        var check = new WGGuideReviewCheckEvent();
        foreach (var page in ev.CheckPages)
        {
            if (ShippedHash(page) is { } hash)
                check.Hashes[page] = hash;
        }

        if (check.Hashes.Count > 0)
            RaiseNetworkEvent(check);
    }

    private void OnResult(WGGuideEditResultEvent ev)
    {
        // A sent suggestion uses one of today's; the next open asks again for the exact count.
        if (ev.Error == null && Status is { Remaining: > 0 } status)
            status.Remaining--;

        SubmitResult?.Invoke(ev);
    }

    private void OnContributors(WGGuideEditContributorsEvent ev)
    {
        _contributors[ev.Page] = ev;
        ContributorsChanged?.Invoke(ev.Page);
    }

    private void OnPageChanged(WGGuideEditPageChangedEvent ev)
    {
        _contributors.Remove(ev.Page);
        _asked.Remove(ev.Page);
        _changes[ev.Page] = (ev.TextHash, ChangeWaitSeconds);
        ContributorsChanged?.Invoke(ev.Page);
    }

    private void OnReviewCount(WGGuideReviewCountEvent ev)
    {
        SetReviewPending(ev.Pending);
    }

    private void SetReviewPending(int pending)
    {
        if (ReviewPending == pending)
            return;

        ReviewPending = pending;
        ReviewCountChanged?.Invoke();
    }

    private void OnAdminStatusUpdated()
    {
        ReviewCountChanged?.Invoke();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<GuideEntryPrototype>())
            _locks = null;
    }
}
