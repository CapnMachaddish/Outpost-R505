using System.Linq;
using Content.Client._WG.GhostEvents;
using Content.Client.Administration.Managers;
using Content.Client.Administration.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Ghost;
using Content.Shared.Administration;
using Content.Shared.Chat;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Roles;
using Robust.Client.Console;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The ghost menu's side of the network and what it remembers between openings: the list, whom the ghost is watching, pins
/// and recent targets. Also the orbit links in chat.
/// </summary>
public sealed partial class GhostOrbitSystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGGhostWatchSystem _observer = default!;

    /// <summary>How long somebody who lost health is marked as just hurt.</summary>
    private static readonly TimeSpan HurtTime = TimeSpan.FromSeconds(30);

    /// <summary>The smallest drop in health that counts as hurt, so bleeding and hunger don't light the list up.</summary>
    private const float HurtDrop = 0.04f;

    /// <summary>How often a folded menu asks about the one target it shows.</summary>
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(2);

    /// <summary>How old a list Next and Previous may go by. An open menu's is never older; a folded one's soon is.</summary>
    private static readonly TimeSpan FreshList = TimeSpan.FromSeconds(6);

    public const string PlayerPanelCommand = "playerpanel";
    public const string NotesCommand = "adminnotes";

    /// <summary>Everything the menu shows, kept while the window is closed.</summary>
    public readonly GhostOrbitModel Model = new();

    private readonly Dictionary<NetEntity, float> _damage = new();
    private readonly Dictionary<NetEntity, TimeSpan> _hurtAt = new();
    private TimeSpan _nextWatch;
    private TimeSpan? _listedAt;
    private int _pendingStep;
    private TimeSpan _pendingSince;

    /// <summary>Raised for every list the server sends.</summary>
    public event Action<GhostOrbitTargetsEvent>? TargetsReceived;

    /// <summary>The list, the watched target, a pin or a notice changed, or the list was dropped.</summary>
    public event Action? Changed;

    /// <summary>The player asked to orbit something.</summary>
    public event Action? OrbitedByHand;

    /// <summary>Pings, and the auto-observer.</summary>
    public WGGhostWatchSystem Observer => _observer;

    /// <summary>The ghost began to orbit something, however it was asked to.</summary>
    public event Action? OrbitStarted;

    /// <summary>What the ghost orbits, or orbited last. Invalid before the first orbit of the round.</summary>
    public NetEntity Watched { get; private set; }

    /// <summary>The ghost still orbits <see cref="Watched"/>.</summary>
    public bool Watching { get; private set; }

    /// <summary>What is known of <see cref="Watched"/>, and the ship or place it is aboard.</summary>
    public GhostOrbitTarget? WatchedTarget { get; private set; }
    public string? WatchedHull { get; private set; }

    /// <summary>What is known of the watched target came from an admin's list or an admin's answer.</summary>
    private bool _watchedByAdmin;

    /// <summary>What the ghost orbited before it was put down elsewhere, until the end of that orbit is heard of too.</summary>
    private NetEntity _left;

    /// <summary>What this client last asked to orbit.</summary>
    private NetEntity _asked;

    /// <summary>That was a layer of a planet's own map, where nothing is orbited.</summary>
    private bool _askedLayer;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<GhostOrbitTargetsEvent>(OnTargets);
        SubscribeNetworkEvent<GhostOrbitWatchEvent>(OnWatch);
        SubscribeNetworkEvent<GhostOrbitArrivedEvent>(OnArrived);
        SubscribeNetworkEvent<GhostNoticeEvent>(OnNotice);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Reset());
        Subs.CVar(_cfg, WGGhostMenuCVars.Grouping, value => Model.Grouping = (GhostMenuGrouping) value, true);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        _admin.AdminStatusUpdated += OnAdminStatus;
        ReadSections();
        ReadFactions();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _admin.AdminStatusUpdated -= OnAdminStatus;
        ClearOutline();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGGhostPlacesPrototype>())
            ReadSections();
        if (args.WasModified<JobPrototype>() || args.WasModified<CompanyPrototype>())
            ReadFactions();
    }

    private void ReadSections()
    {
        Model.Sections = _prototypes.EnumeratePrototypes<WGGhostPlacesPrototype>().OrderBy(section => section.Order).ThenBy(section => section.ID, StringComparer.Ordinal).ToList();
    }

    private void ReadFactions()
    {
        Model.Factions = GhostOrbitFactions.WithJobs(_prototypes, Loc);
    }

    /// <summary>Asks for the whole list, with the NPCs when they are wanted.</summary>
    public void RequestTargets(bool npcs = false)
    {
        EntityManager.System<Content.Client._WG.NpcCrew.WGCrewUiDiagnosticsSystem>().Request("ghost");
        RaiseNetworkEvent(new GhostOrbitRequestEvent { Npcs = npcs });
    }

    /// <summary>Asks about the watched target alone, for a bar that no list keeps up to date.</summary>
    public void RequestWatched()
    {
        if (!Watched.Valid || _timing.RealTime < _nextWatch)
            return;

        _nextWatch = _timing.RealTime + WatchInterval;
        RaiseNetworkEvent(new GhostOrbitWatchRequestEvent(Watched));
    }

    /// <summary>Orbits a target, in place of a step still waiting for its list.</summary>
    /// <param name="byHand">The player asked for it, and not the auto-observer.</param>
    public void Orbit(NetEntity target, bool byHand = true)
    {
        if (byHand)
            OrbitedByHand?.Invoke();

        _pendingStep = 0;
        _asked = target;
        _askedLayer = false;
        if (target == _left)
            _left = NetEntity.Invalid;
        RaiseNetworkEvent(new GhostOrbitWarpEvent(target));
    }

    /// <summary>Goes to a target as a click on its name does: to a planet where most people are, and orbits anything else.</summary>
    public void Visit(NetEntity target)
    {
        if (Model.TryGet(target, out var known) && known.Planet is { } planet)
            GoTo(target, GhostOrbitModel.Busiest(planet));
        else
            Orbit(target);
    }

    /// <summary>Goes to a layer of a planet. Its space is the planet itself, which is orbited; the others are only gone to.</summary>
    public void GoTo(NetEntity planet, GhostPlanetLayer layer)
    {
        if (layer == GhostPlanetLayer.Space)
        {
            Orbit(planet);
            return;
        }

        OrbitedByHand?.Invoke();
        _pendingStep = 0;
        _asked = planet;
        _askedLayer = true;
        RaiseNetworkEvent(new GhostOrbitLayerEvent(planet, layer));
    }

    /// <summary>Whether a click on a planet opens a line for each of its layers, by the player's setting.</summary>
    public bool OpensToLines(GhostOrbitTarget target)
    {
        return target.Planet is { Surface: true } && (GhostMenuPlanets) _cfg.GetCVar(WGGhostMenuCVars.Planets) == GhostMenuPlanets.Lines;
    }

    /// <summary>
    /// Orbits whoever comes next or before in the tour the player picked. With no list, or one from before the menu was
    /// folded up or closed, it asks for a new one and steps when that comes: whoever was next may be gone.
    /// </summary>
    public void Step(int step)
    {
        OrbitedByHand?.Invoke();
        if (_listedAt is not { } at || _timing.RealTime - at > FreshList)
        {
            _pendingStep = step;
            _pendingSince = _timing.RealTime;
            RequestTargets(Model.NpcsListed);
            return;
        }

        var mode = (GhostMenuNext) _cfg.GetCVar(WGGhostMenuCVars.Next);
        if (Model.Step(Model.Build(), Watched, step, mode) is { } next)
            Visit(next);
    }

    /// <summary>The ship the watched target is aboard, or its owner's when it is a ship.</summary>
    public NetEntity WatchedLink()
    {
        if (WatchedTarget is not { } target)
            return NetEntity.Invalid;

        if (target.Category == GhostOrbitCategory.Ship)
            return target.Owner;

        return target.Hull == target.Entity ? NetEntity.Invalid : target.Hull;
    }

    /// <summary>A name for the watched target before the server has said anything of it.</summary>
    public string WatchedName()
    {
        return TryGetEntity(Watched, out var uid) && TryComp(uid, out MetaDataComponent? meta) ? meta.EntityName : string.Empty;
    }

    public bool CanOpenPlayerPanel() => _admin.CanCommand(PlayerPanelCommand);

    /// <summary>Whether the admin tools of an entry are there: each is a command, with its own permission.</summary>
    public bool CanDo(string command) => _admin.CanCommand(command);

    /// <summary>Runs an admin command on whoever plays a target.</summary>
    public void Do(string command, GhostOrbitTarget target)
    {
        if (target.Username is { } username && CanDo(command))
            _console.ExecuteCommand($"{command} \"{username}\"");
    }

    public bool CanAhelp() => _admin.HasFlag(AdminFlags.Adminhelp);

    /// <summary>Opens the admin help window on whoever plays a target.</summary>
    public void OpenAhelp(GhostOrbitTarget target)
    {
        foreach (var info in EntityManager.System<AdminSystem>().PlayerList)
        {
            if (info.Username != target.Username)
                continue;

            _console.ExecuteCommand($"openahelp \"{info.SessionId}\"");
            return;
        }
    }

    /// <summary>Opens the player panel on whoever plays a target.</summary>
    public void OpenPlayerPanel(GhostOrbitTarget target)
    {
        if (target.Username is { } username && CanOpenPlayerPanel())
            _console.ExecuteCommand($"{PlayerPanelCommand} \"{username}\"");
    }

    /// <summary>Keeps an event in the list while the player looks at it, or lets go of the last one.</summary>
    public void Hold(GhostOrbitTarget? target)
    {
        var over = Model.HeldIsOver;
        Model.Hold(target);
        if (over && !Model.HeldIsOver)
            Changed?.Invoke();
    }

    public void TogglePin(NetEntity entity)
    {
        Model.TogglePin(entity);
        Changed?.Invoke();
    }

    /// <summary>Whether a target lost health within the last half minute, by the lists this client was sent.</summary>
    public bool JustHurt(NetEntity entity)
    {
        return _hurtAt.TryGetValue(entity, out var at) && _timing.RealTime - at < HurtTime;
    }

    /// <summary>Works out what is near again, from where the ghost is now.</summary>
    public void Measure()
    {
        if (_player.LocalEntity is { } local && Exists(local))
            Model.Measure(_transform.GetMapCoordinates(local));
    }

    /// <summary>Game time since something began.</summary>
    public TimeSpan Since(TimeSpan started)
    {
        var since = _timing.CurTime - started;
        return since < TimeSpan.Zero ? TimeSpan.Zero : since;
    }

    /// <summary>
    /// Puts an orbit link in front of a chat message with a source entity, while the local player is a ghost.
    /// </summary>
    public void AddChatLink(ChatMessage msg)
    {
        // An admin alert gets the admin follow link instead (AdminFollowLinkSystem).
        if (!msg.SenderEntity.Valid
            || msg.Channel == ChatChannel.AdminAlert
            || _player.LocalEntity is not { } local
            || !HasComp<GhostComponent>(local)
            || GetNetEntity(local) == msg.SenderEntity)
            return;

        msg.WrappedMessage = $"[{GhostOrbitLinkTag.TagName}={msg.SenderEntity.Id}/] {msg.WrappedMessage}";
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_pointedAt.Valid || _outlined != null)
            UpdateOutline();
        UpdateVerbs();

        // The follow is the server's word, so an orbit from chat, a notice or a verb shows here too.
        var now = NetEntity.Invalid;
        if (_player.LocalEntity is { } local && HasComp<GhostComponent>(local) && TryComp<FollowerComponent>(local, out var follower)
            && TryGetNetEntity(follower.Following, out var following))
            now = following.Value;

        if (now.Valid && now == _left)
            now = NetEntity.Invalid;
        else
            _left = NetEntity.Invalid;

        if (now.Valid && now != Watched)
        {
            Watch(now, true);
            return;
        }

        if (now.Valid == Watching)
            return;

        Watching = now.Valid;
        if (Watching)
            OrbitStarted?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>A target that isn't followed was reached: it is the last one, with nothing to orbit.</summary>
    private void OnArrived(GhostOrbitArrivedEvent ev)
    {
        // Asked to go back since, the ghost orbits it again or is about to. Gone to a planet's ground, it orbits the planet no more.
        _left = Watching && (Watched != _asked || _askedLayer) ? Watched : NetEntity.Invalid;
        Watch(ev.Target, false);
    }

    private void Watch(NetEntity entity, bool watching)
    {
        Watched = entity;
        Watching = watching;
        _pendingStep = 0;
        WatchedTarget = Model.TryGet(entity, out var known) ? known : null;
        WatchedHull = WatchedTarget is { } target ? Model.AboardOf(target) : null;
        _watchedByAdmin = Model.Admin;
        _nextWatch = TimeSpan.Zero;
        Model.Remember(entity);
        OrbitStarted?.Invoke();
        Changed?.Invoke();
    }

    private void OnTargets(GhostOrbitTargetsEvent ev)
    {
        // An admin's list still on its way when they gave their powers up.
        if (ev.Admin && !_admin.IsActive())
            return;

        NoteDamage(ev.Targets);
        Model.Set(ev);
        _listedAt = _timing.RealTime;
        if (Model.TryGet(Watched, out var target))
        {
            WatchedTarget = target;
            WatchedHull = Model.AboardOf(target);
            _watchedByAdmin = ev.Admin;
        }

        TargetsReceived?.Invoke(ev);
        Changed?.Invoke();

        if (_pendingStep == 0)
            return;

        var step = _pendingStep;
        _pendingStep = 0;

        // An answer this late is to some other question.
        if (_timing.RealTime - _pendingSince <= FreshList)
            Step(step);
    }

    private void OnWatch(GhostOrbitWatchEvent ev)
    {
        if (ev.Entity != Watched || ev.Admin && !_admin.IsActive())
            return;

        WatchedTarget = ev.Target;
        WatchedHull = ev.Hull;
        _watchedByAdmin = ev.Admin;

        // Nothing to go back to, so there is no last one either.
        if (ev.Target == null && !Watching)
            Watched = NetEntity.Invalid;
        Changed?.Invoke();
    }

    private void OnNotice(GhostNoticeEvent ev)
    {
        Model.AddNotice(ev);
        Changed?.Invoke();
    }

    /// <summary>What only an admin may know leaves with the powers: usernames, hidden places and the rest.</summary>
    private void OnAdminStatus()
    {
        if (_admin.IsActive() || !Model.Admin && !_watchedByAdmin)
            return;

        Model.Clear();
        Model.Filter.Clear();
        _listedAt = null;
        WatchedTarget = null;
        WatchedHull = null;
        _watchedByAdmin = false;
        _nextWatch = TimeSpan.Zero;
        Changed?.Invoke();
    }

    private void Reset()
    {
        Model.Reset();
        _damage.Clear();
        _hurtAt.Clear();
        _pendingStep = 0;
        _listedAt = null;
        _left = NetEntity.Invalid;
        _asked = NetEntity.Invalid;
        Watched = NetEntity.Invalid;
        Watching = false;
        WatchedTarget = null;
        WatchedHull = null;
        _watchedByAdmin = false;
        Changed?.Invoke();
    }

    private void NoteDamage(List<GhostOrbitTarget> targets)
    {
        foreach (var target in targets)
        {
            if (target.Damage is not { } damage || !GhostOrbitModel.IsPerson(target))
                continue;

            if (_damage.TryGetValue(target.Entity, out var before) && damage - before >= HurtDrop)
                _hurtAt[target.Entity] = _timing.RealTime;
            _damage[target.Entity] = damage;
        }
    }
}
