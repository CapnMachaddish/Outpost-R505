using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Headshot;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Polymorph.Components;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Headshot;

/// <summary>
/// Gives spawned characters their profile headshots and shows them to examiners who can see their face; the adult
/// one goes out with the examine card's adult description. Images are fetched once per URL and handed to a client
/// only for hashes it was shown.
/// </summary>
public sealed partial class HeadshotSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedGenitalsSystem _genitals = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    private const int MaxCachedUrls = 256;
    private static readonly TimeSpan PreviewCooldown = TimeSpan.FromSeconds(3);

    private HeadshotFetcher _fetcher = default!;

    /// <summary>Fetches by URL, shared by every character and preview that uses it. Failures are dropped.</summary>
    private readonly Dictionary<string, Task<HeadshotResult>> _fetches = new();

    /// <summary>Hash of each successfully fetched URL.</summary>
    private readonly Dictionary<string, string> _hashes = new();

    private readonly Dictionary<string, byte[]> _images = new();

    /// <summary>Hashes each session was shown and hasn't downloaded yet; the only ones it may request.</summary>
    private readonly Dictionary<ICommonSession, HashSet<string>> _shown = new();

    /// <summary>Every hash each session was shown this round, told when staff remove one.</summary>
    private readonly Dictionary<ICommonSession, HashSet<string>> _seen = new();

    private readonly Dictionary<ICommonSession, TimeSpan> _nextPreview = new();

    public override void Initialize()
    {
        base.Initialize();

        _fetcher = new HeadshotFetcher(Log);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, OnAnatomyChanged);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnAnatomyChanged);

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<HeadshotComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<HeadshotComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        InitializeAi();
        SubscribeNetworkEvent<HeadshotRequestEvent>(OnRequest);
        SubscribeNetworkEvent<HeadshotPreviewRequestEvent>(OnPreviewRequest);

        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
        _fetcher.Dispose();
    }

    /// <summary>Whether the face is visible, by the same rule that hides a name behind "Unknown".</summary>
    public bool IsFaceVisible(EntityUid uid)
    {
        var ev = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(uid, ev);
        return !ev.Cancelled;
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (!_cfg.GetCVar(HeadshotCVars.Enabled))
            return;

        var url = ev.Profile.HeadshotUrl ?? string.Empty;
        // Like the adult description, only a body that may carry anatomy keeps it.
        var nsfwUrl = _genitals.AnatomyEnabled && ev.Profile.Genitals?.NsfwHeadshotUrl is { Length: > 0 } adult
                      && _genitals.IsEligible(ev.Profile.Age, ev.Profile.Species.Id)
            ? adult
            : string.Empty;
        if (url.Length == 0 && nsfwUrl.Length == 0)
            return;

        var headshot = EnsureComp<HeadshotComponent>(ev.Mob);
        headshot.SpawnName = Name(ev.Mob);
        headshot.Player = ev.Player.UserId;
        headshot.Url = url;
        headshot.Hash = null;
        headshot.NsfwUrl = nsfwUrl;
        headshot.NsfwHash = null;

        if (url.Length > 0)
        {
            _adminLog.Add(LogType.Identity, LogImpact.Low, $"{ToPrettyString(ev.Mob):player} spawned with headshot {url}");
            Load(ev.Mob, url, nsfw: false);
        }

        if (nsfwUrl.Length > 0)
        {
            _adminLog.Add(LogType.Identity, LogImpact.Low, $"{ToPrettyString(ev.Mob):player} spawned with adult headshot {nsfwUrl}");
            Load(ev.Mob, nsfwUrl, nsfw: true);
        }
    }

    private async void Load(EntityUid uid, string url, bool nsfw)
    {
        var result = await GetOrFetch(url);
        if (result.Hash == null || !TryComp<HeadshotComponent>(uid, out var headshot))
            return;

        if (nsfw && _genitals.AnatomyEnabled && headshot.NsfwUrl == url)
            headshot.NsfwHash = result.Hash;
        else if (!nsfw && headshot.Url == url)
            headshot.Hash = result.Hash;
    }

    /// <summary>
    /// The adult headshot's hash, which the examiner's client may then download. The caller has checked the
    /// examiner may read the character's anatomy and can see their face. Null when there is none.
    /// </summary>
    public string? ShowNsfw(EntityUid target, ICommonSession examiner)
    {
        if (!_genitals.AnatomyEnabled || !_cfg.GetCVar(HeadshotCVars.Enabled)
            || !TryComp<HeadshotComponent>(target, out var headshot)
            || headshot.NsfwHash is not { } hash)
            return null;

        Allow(examiner, hash);
        return hash;
    }

    /// <summary>
    /// The headshot's hash for a chat line, which the listener's client may then download. Null unless the speaker is in
    /// the listener's view with their face uncovered, at any distance they could be examined from, and never for someone
    /// under another name or disguise.
    /// </summary>
    public string? ShowInChat(EntityUid speaker, EntityUid listener, ICommonSession session)
    {
        if (!TryComp<HeadshotComponent>(speaker, out var headshot)
            || headshot.Hash is not { } hash
            || !_cfg.GetCVar(HeadshotCVars.Enabled)
            || Name(speaker) != headshot.SpawnName
            || Identity.Name(speaker, EntityManager, listener) != headshot.SpawnName
            || HasComp<ChameleonDisguisedComponent>(speaker)
            || !IsFaceVisible(speaker)
            || !_examine.CanExamine(listener, speaker)
            || !HasComp<GhostComponent>(listener) && IsShutAway(speaker, listener))
            return null;

        Allow(session, hash);
        return hash;
    }

    /// <summary>Whether a speaker is inside something that hides them, such as a locker, and the listener isn't in there too.</summary>
    private bool IsShutAway(EntityUid speaker, EntityUid listener)
    {
        foreach (var container in _containers.GetContainingContainers(speaker))
        {
            if (!container.ShowContents && !_containers.GetContainingContainers(listener).Contains(container))
                return true;
        }

        return false;
    }

    /// <summary>Lets a session download a headshot it is being shown.</summary>
    private void Allow(ICommonSession session, string hash)
    {
        _shown.GetOrNew(session).Add(hash);
        _seen.GetOrNew(session).Add(hash);
    }

    /// <summary>Takes a character's headshots away, and off the screens of the players who were shown them.</summary>
    public void RemoveHeadshots(Entity<HeadshotComponent> ent)
    {
        var hash = ent.Comp.Hash;
        var nsfwHash = ent.Comp.NsfwHash;
        RemComp<HeadshotComponent>(ent);
        Withdraw(hash);
        Withdraw(nsfwHash);
    }

    private void Withdraw(string? hash)
    {
        if (hash == null)
            return;

        foreach (var (session, seen) in _seen)
        {
            if (!seen.Remove(hash))
                continue;

            if (_shown.TryGetValue(session, out var shown))
                shown.Remove(hash);

            RaiseNetworkEvent(new HeadshotRemovedEvent(hash), session);
        }
    }

    private void OnExamined(Entity<HeadshotComponent> ent, ref ExaminedEvent args)
    {
        Show(ent, ent.Comp, args);
    }

    /// <summary>Shows a headshot on what is being examined, to an examiner near enough to see its face.</summary>
    private void Show(EntityUid examined, HeadshotComponent headshot, ExaminedEvent args)
    {
        if (headshot.Hash is not { } hash
            || !args.IsInDetailsRange
            || !_cfg.GetCVar(HeadshotCVars.Enabled)
            || !TryComp<ActorComponent>(args.Examiner, out var actor)
            || !IsFaceVisible(examined))
            return;

        Allow(actor.PlayerSession, hash);
        RaiseNetworkEvent(new HeadshotShowEvent(GetNetEntity(examined), hash), actor.PlayerSession);
    }

    /// <summary>Revoke outstanding adult portrait downloads, leaving normal requests intact.</summary>
    private void OnAnatomyChanged(bool enabled)
    {
        if (enabled)
            return;

        var query = AllEntityQuery<HeadshotComponent>();
        while (query.MoveNext(out _, out var portrait))
        {
            if (portrait.NsfwHash is not { } hash)
                continue;

            foreach (var shown in _shown.Values)
                shown.Remove(hash);
        }
    }

    private void OnRequest(HeadshotRequestEvent msg, EntitySessionEventArgs args)
    {
        if (msg.Hash is not { } hash
            || !_shown.TryGetValue(args.SenderSession, out var shown)
            || !shown.Remove(hash)
            || !_images.TryGetValue(hash, out var png))
            return;

        RaiseNetworkEvent(new HeadshotImageEvent(hash, png), args.SenderSession);
    }

    private async void OnPreviewRequest(HeadshotPreviewRequestEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var url = msg.Url?.Trim() ?? string.Empty;

        if (!_cfg.GetCVar(HeadshotCVars.Enabled))
        {
            RaiseNetworkEvent(new HeadshotPreviewResultEvent(url, null, "wg-headshot-error-disabled"), session);
            return;
        }

        var now = _timing.RealTime;
        if (_nextPreview.TryGetValue(session, out var next) && now < next)
        {
            RaiseNetworkEvent(new HeadshotPreviewResultEvent(url, null, "wg-headshot-error-cooldown"), session);
            return;
        }

        _nextPreview[session] = now + PreviewCooldown;
        var result = await GetOrFetch(url);
        if (session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(new HeadshotPreviewResultEvent(url, result.Png, result.Error), session);
    }

    private Task<HeadshotResult> GetOrFetch(string url)
    {
        if (_fetches.TryGetValue(url, out var existing))
            return existing;

        if (!HeadshotRules.IsValid(url, out var reason))
            return Task.FromResult(HeadshotResult.Fail(reason));

        var uri = new Uri(url);
        if (!HeadshotRules.IsHostAllowed(uri.Host, _cfg.GetCVar(HeadshotCVars.AllowedHosts)))
            return Task.FromResult(HeadshotResult.Fail("wg-headshot-error-not-allowed"));

        if (_fetches.Count >= MaxCachedUrls)
            TrimCache();

        var task = FetchAndStore(url, uri);
        _fetches[url] = task;
        return task;
    }

    private async Task<HeadshotResult> FetchAndStore(string url, Uri uri)
    {
        HeadshotResult result;
        try
        {
            result = await _fetcher.FetchAsync(uri, _cfg.GetCVar(HeadshotCVars.MaxDownloadKb) * 1024L);
        }
        catch (Exception e)
        {
            Log.Error($"Headshot fetch from {uri.Host} threw: {e}");
            result = HeadshotResult.Fail("wg-headshot-error-download");
        }

        // Awaits resume on the game thread, so the caches are only touched there.
        if (result is { Hash: { } hash, Png: { } png })
        {
            _hashes[url] = hash;
            _images[hash] = png;
        }
        else
        {
            _fetches.Remove(url);
        }

        return result;
    }

    /// <summary>Drops finished fetches no live character uses, and their images.</summary>
    private void TrimCache()
    {
        var used = new HashSet<string>();
        var query = EntityQueryEnumerator<HeadshotComponent>();
        while (query.MoveNext(out var headshot))
        {
            used.Add(headshot.Url);
            used.Add(headshot.NsfwUrl);
        }

        foreach (var (url, task) in _fetches.ToArray())
        {
            if (!task.IsCompleted || used.Contains(url))
                continue;

            _fetches.Remove(url);
            _hashes.Remove(url);
        }

        var keep = _hashes.Values.ToHashSet();
        foreach (var hash in _images.Keys.ToArray())
        {
            if (!keep.Contains(hash))
                _images.Remove(hash);
        }
    }

    private void OnGetVerbs(Entity<HeadshotComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        AddRemoveVerb(ent, args);
    }

    /// <summary>Lets staff take a character's headshots away.</summary>
    private void AddRemoveVerb(Entity<HeadshotComponent> ent, GetVerbsEvent<Verb> args)
    {
        if (!TryComp<ActorComponent>(args.User, out var actor)
            || !_admin.HasAdminFlag(actor.PlayerSession, AdminFlags.Admin))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-headshot-admin-remove"),
            Category = VerbCategory.Admin,
            Impact = LogImpact.Medium,
            ConfirmationPopup = true,
            Act = () =>
            {
                _adminLog.Add(LogType.Identity, LogImpact.Medium,
                    $"{ToPrettyString(user):actor} removed the headshots {ent.Comp.Url} and {ent.Comp.NsfwUrl} (adult) from {ToPrettyString(ent):target}");
                RemoveHeadshots(ent);
            },
        });
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _fetches.Clear();
        _hashes.Clear();
        _images.Clear();
        _shown.Clear();
        _seen.Clear();
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        _shown.Remove(args.Session);
        _seen.Remove(args.Session);
        _nextPreview.Remove(args.Session);
    }
}
