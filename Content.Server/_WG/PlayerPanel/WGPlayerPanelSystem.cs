using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Reflection;

namespace Content.Server._WG.PlayerPanel;

/// <summary>
/// The frame of the Player Panel: finds the sections, works out whom a panel is open on, checks and logs every action
/// and keeps the open panels fresh. Each open panel is a <see cref="WGPlayerPanelEui"/>.
/// </summary>
public sealed partial class WGPlayerPanelSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IDynamicTypeFactory _factory = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IReflectionManager _reflection = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private WGPlayerPanelHistorySystem _history = default!;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RosterInterval = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, WGPlayerPanelSection> _sections = new();
    private readonly Dictionary<ICommonSession, WGPlayerPanelEui> _panels = new();

    /// <summary>Usernames of players opened by name who weren't on this server run.</summary>
    private readonly Dictionary<NetUserId, string> _names = new();

    private bool _found;
    private TimeSpan _refreshTimer;
    private TimeSpan _rosterTimer;

    /// <summary>The panels that are open, one per admin.</summary>
    public IReadOnlyCollection<WGPlayerPanelEui> Panels => _panels.Values;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeNetworkEvent<WGPlayerPanelOpenEvent>(OnOpenRequest);
        _admin.OnPermsChanged += OnPermsChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _admin.OnPermsChanged -= OnPermsChanged;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_panels.Count == 0)
            return;

        var elapsed = TimeSpan.FromSeconds(frameTime);
        _refreshTimer += elapsed;
        _rosterTimer += elapsed;

        if (_rosterTimer >= RosterInterval)
        {
            _rosterTimer = TimeSpan.Zero;
            UpdateRoster();
        }

        if (_refreshTimer < RefreshInterval)
            return;

        _refreshTimer = TimeSpan.Zero;
        foreach (var panel in _panels.Values.ToArray())
        {
            panel.Refresh();
        }
    }

    #region Sections

    /// <summary>Every section, in the order the window shows them.</summary>
    public IEnumerable<WGPlayerPanelSection> Sections
    {
        get
        {
            FindSections();
            return _sections.Values.OrderBy(section => section.Order).ThenBy(section => section.Id, StringComparer.Ordinal);
        }
    }

    /// <summary>The section with this id, or null.</summary>
    public WGPlayerPanelSection? Section(string id)
    {
        FindSections();
        return _sections.GetValueOrDefault(id);
    }

    /// <summary>
    /// Adds a section. Those in the game's own assemblies are found by themselves; this is for a test, whose classes
    /// aren't looked through.
    /// </summary>
    public void Register(WGPlayerPanelSection section)
    {
        FindSections();
        Add(section);
    }

    /// <summary>Takes a section out again.</summary>
    public void Unregister(string id)
    {
        _sections.Remove(id);
    }

    private void FindSections()
    {
        if (_found)
            return;

        _found = true;
        foreach (var type in _reflection.GetAllChildren<WGPlayerPanelSection>())
        {
            Add((WGPlayerPanelSection) _factory.CreateInstance(type, inject: false));
        }
    }

    private void Add(WGPlayerPanelSection section)
    {
        EntityManager.EntitySysManager.DependencyCollection.InjectDependencies(section);
        if (!_sections.TryAdd(section.Id, section))
            Log.Error($"Two Player Panel sections have the id {section.Id}: {_sections[section.Id].GetType()} and {section.GetType()}.");
    }

    #endregion

    #region Opening

    /// <summary>
    /// Opens the panel on a player for an admin, or turns the one they have open to that player. Other tools can name
    /// the tab to show, by the section's id. Without a player it opens to look for one, with the keyboard in the search;
    /// with one the keyboard stays where it is, so the admin can go on walking.
    /// </summary>
    public void Open(ICommonSession admin, NetUserId? user = null, string? username = null, string? tab = null, int? slot = null)
    {
        if (!_admin.HasAdminFlag(admin, WGPlayerPanelIds.Base))
            return;

        if (user is { } named && username != null)
            _names[named] = username;

        if (!_panels.TryGetValue(admin, out var panel))
        {
            panel = new WGPlayerPanelEui(this);
            _eui.OpenEui(panel, admin);
            // Not from Opened: the client hears of the window only after that has run.
            UpdateRoster();
            panel.SendRoster(new WGPlayerPanelRosterMessage(true, _roster.Values.ToList(), new List<NetUserId>()));
        }

        // A tab nobody has is left out, and the one that is open stays.
        if (user is { } picked)
            panel.Select(picked, slot, tab != null && Section(tab) is { } wanted && WGPlayerPanelIds.IsTab(wanted.Id, wanted.Tab) ? tab : null);
        panel.BringForward(user == null);
    }

    /// <summary>Opens the panel on whoever has, or last had, a body or ghost. False if no player ever did.</summary>
    public bool TryOpen(ICommonSession admin, EntityUid body, string? tab = null)
    {
        if (!TryGetAccount(body, out var user))
            return false;

        Open(admin, user, tab: tab);
        return true;
    }

    private void OnOpenRequest(WGPlayerPanelOpenEvent ev, EntitySessionEventArgs args)
    {
        if (TryGetEntity(ev.Body, out var body))
            TryOpen(args.SenderSession, body.Value);
    }

    /// <summary>Called by a panel that has opened.</summary>
    public void PanelOpened(WGPlayerPanelEui panel)
    {
        _panels[panel.Player] = panel;
    }

    /// <summary>Called by a panel that has closed.</summary>
    public void PanelClosed(WGPlayerPanelEui panel)
    {
        if (_panels.TryGetValue(panel.Player, out var open) && open == panel)
            _panels.Remove(panel.Player);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (_panels.TryGetValue(args.Player, out var panel))
        {
            if (_admin.HasAdminFlag(args.Player, WGPlayerPanelIds.Base))
                panel.Reload();
            else
                panel.Close();
        }

        SendBodies(args.Player);
    }

    #endregion

    #region Requests

    /// <summary>The flags a viewer holds right now; none while de-adminned.</summary>
    public AdminFlags Flags(ICommonSession viewer)
    {
        return _admin.GetAdminData(viewer)?.Flags ?? AdminFlags.None;
    }

    /// <summary>Reads who and what a request is about. Null if the viewer may not use the panel, or nobody knows the player.</summary>
    public WGPlayerPanelRequest? Request(ICommonSession viewer, NetUserId user, int? slot = null, bool confirmed = false)
    {
        if (!_admin.HasAdminFlag(viewer, WGPlayerPanelIds.Base) || Subject(user, slot) is not { } subject)
            return null;

        return new WGPlayerPanelRequest(viewer, Flags(viewer), subject) { Confirmed = confirmed };
    }

    /// <summary>The player as they are now, connected or not. Null for an account nobody has opened or seen.</summary>
    public WGPlayerPanelSubject? Subject(NetUserId user, int? slot = null)
    {
        _player.TryGetSessionById(user, out var session);
        var name = session?.Name;
        if (name == null && _player.TryGetPlayerData(user, out var data))
            name = data.UserName;

        name ??= _names.GetValueOrDefault(user);
        if (name == null)
            return null;

        _mind.TryGetMind(user, out var mindId, out var mind);
        return new WGPlayerPanelSubject
        {
            User = user,
            Username = name,
            Session = session,
            Mind = mindId,
            Body = FindBody(user, session, mind),
            Slot = slot,
        };
    }

    /// <summary>Why the viewer can't see a section, in words, or null when they can.</summary>
    public string? Refusal(WGPlayerPanelSection section, WGPlayerPanelRequest request)
    {
        if (!Sees(section, request))
            return Loc.GetString("wg-player-panel-result-no-permission");

        return Missing(section.Works, request.Subject) is { } missing ? Loc.GetString(missing) : null;
    }

    private static bool Sees(WGPlayerPanelSection section, WGPlayerPanelRequest request)
    {
        return request.Has(WGPlayerPanelIds.Base) && request.Has(section.Flags) && section.Allows(request) && section.Applies(request.Subject);
    }

    private static LocId? Missing(WGPlayerPanelWorks works, WGPlayerPanelSubject subject)
    {
        if ((works & subject.Open) != 0)
            return null;

        return subject.Slot != null ? "wg-player-panel-blocked-saved" : "wg-player-panel-blocked-round";
    }

    /// <summary>The name of the character that is open: the saved one's, or the body's.</summary>
    private string CharacterOf(WGPlayerPanelSubject subject)
    {
        if (subject.Slot is not { } slot)
            return subject.Body is { } body ? Name(body) : string.Empty;

        return _prefs.TryGetCachedPreferences(subject.User, out var prefs) && prefs.Characters.TryGetValue(slot, out var profile)
            ? profile.Name
            : string.Empty;
    }

    /// <summary>What the window needs to draw itself: the player, and the sections the viewer may see.</summary>
    public WGPlayerPanelView BuildView(WGPlayerPanelRequest request)
    {
        var subject = request.Subject;
        var view = new WGPlayerPanelView
        {
            User = subject.User,
            Username = subject.Username,
            Character = CharacterOf(subject),
            Slot = subject.Slot,
            Body = GetNetEntity(subject.Body),
            Connected = subject.Session != null,
            ViewerFlags = request.Flags,
        };

        var seen = Sections.Where(section => Sees(section, request)).ToList();
        foreach (var section in seen)
        {
            // A section whose tab the viewer can't see has nowhere to stand.
            if (section.Tab != WGPlayerPanelIds.Header && seen.All(tab => tab.Id != section.Tab || tab.Tab != tab.Id))
                continue;

            view.Sections.Add(new WGPlayerPanelSectionInfo
            {
                Id = section.Id,
                Tab = section.Tab,
                Name = section.Name,
                Icon = section.Icon,
                Blocked = Missing(section.Works, subject),
                Actions = section.Actions.Select(action => new WGPlayerPanelActionInfo
                {
                    Id = action.Id,
                    Name = action.Name,
                    Warning = action.Warning,
                    Needs = action.Flags,
                    Or = action.Or,
                    Blocked = Missing(action.Works ?? section.Works, subject),
                }).ToList(),
            });
        }

        return view;
    }

    /// <summary>
    /// Runs a section's action for a viewer: checks what they may do and what the action works on, asks for the second
    /// press, writes the log and brings every panel on that player up to date.
    /// </summary>
    public async Task<WGPlayerPanelResult> Run(ICommonSession viewer, NetUserId user, int? slot, string sectionId, string actionId,
        WGPlayerPanelArgs? args = null, bool confirmed = false)
    {
        if (Request(viewer, user, slot, confirmed) is not { } request)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-no-permission"));

        if (Section(sectionId) is not { } section || section.Actions.FirstOrDefault(a => a.Id == actionId) is not { } action)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-unknown"));

        if (!Sees(section, request) || !WGPlayerPanelIds.Allowed(request.Flags, action.Flags, action.Or))
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-no-permission"));

        if (Missing(action.Works ?? section.Works, request.Subject) is { } missing)
            return WGPlayerPanelResult.Fail(Loc.GetString(missing));

        if (action.Warning != null && !confirmed)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-unconfirmed"));

        // Read before the action, which may leave no body to name.
        var target = request.Subject.Body is { } body && !Deleted(body) ? ToPrettyString(body) : (EntityStringRepresentation?) null;
        WGPlayerPanelResult result;
        try
        {
            result = await section.RunAsync(request, actionId, args);
        }
        catch (Exception e)
        {
            // It may have saved something before it stopped. The server log gets the error itself.
            Audit(request, section, action, target, $"uncertain: stopped by {e.GetType().Name}, something may have changed", await HasRecord(user));
            throw;
        }

        Audit(request, section, action, target, $"{(result.Done ? "done" : "failed")}: {result.Log ?? result.Text}", await HasRecord(user));

        if (result.Done && !action.Quiet)
            _history.Add(user, WGPlayerPanelMoment.Staff, Loc.GetString("wg-player-panel-moment-staff", ("staff", viewer.Name), ("action", Loc.GetString(action.Name))));

        Refresh(user, sectionId);
        return result;
    }

    /// <summary>
    /// Whether the viewer may still run an action now. For an action that waited: rights can be taken away while the
    /// database answers.
    /// </summary>
    public bool StillAllowed(WGPlayerPanelRequest request, WGPlayerPanelSection section, string actionId)
    {
        return Request(request.Viewer, request.Subject.User, request.Subject.Slot) is { } now
               && Sees(section, now)
               && section.Actions.FirstOrDefault(a => a.Id == actionId) is { } action
               && WGPlayerPanelIds.Allowed(now.Flags, action.Flags, action.Or);
    }

    /// <summary>
    /// Whether the database knows the player. A log that names an account it doesn't know can't be stored, and takes the
    /// logs written with it down too. Whoever connected since the server started is known.
    /// </summary>
    private async Task<bool> HasRecord(NetUserId user)
    {
        if (_player.TryGetPlayerData(user, out _))
            return true;

        try
        {
            return await _db.GetPlayerRecordByUserId(user) != null;
        }
        catch (Exception e)
        {
            // The action is done already, so its log is written all the same, by name.
            Log.Error($"Failed to look up {user} for an admin log: {e}");
            return false;
        }
    }

    private void Audit(WGPlayerPanelRequest request, WGPlayerPanelSection section, WGPlayerPanelAction action,
        EntityStringRepresentation? target, string outcome, bool known)
    {
        var impact = action.Quiet ? LogImpact.Low : action.Impact;
        // By account, so the entry is among the player's logs without a session or a body.
        object player = known ? new WGLogAccount(request.Subject.Username, request.Subject.User.UserId) : request.Subject.Username;
        var what = request.Subject.Slot is { } slot ? $"saved character {slot} of " : string.Empty;
        var how = $"{section.Id}/{action.Id}, {outcome}";
        if (target is { } body)
            _adminLog.Add(LogType.WGPlayerPanel, impact, $"{request.Viewer:actor} used the Player Panel on {what}{player:player} ({body:subject}), {how}");
        else
            _adminLog.Add(LogType.WGPlayerPanel, impact, $"{request.Viewer:actor} used the Player Panel on {what}{player:player}, {how}");
    }

    /// <summary>
    /// Sends a section again to everyone who has it open on this player, database part included. For a module whose
    /// data changed by another way than the panel.
    /// </summary>
    public void Refresh(NetUserId user, string section)
    {
        foreach (var panel in _panels.Values.ToArray())
        {
            if (panel.User == user)
                panel.ReloadSection(section);
        }
    }

    #endregion

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _accounts.Clear();
        _bodies.Clear();
        _visited.Clear();
        foreach (var admin in _admin.ActiveAdmins)
        {
            SendBodies(admin);
        }
    }
}
