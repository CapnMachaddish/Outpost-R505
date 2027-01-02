using System.Linq;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server._WG.Shards.Load;
using Content.Server._WG.Wolfden.Events;
using Content.Server._WG.Wolfden.Homes;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared._WG.Wolfden.Panel;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Maps;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Wolfden.Panel;

/// <summary>
/// The Wolfden panel: every zone, everybody who is on, and how the server is, in one window for staff. Each open panel is a
/// <see cref="WGDenPanelEui"/>; this system builds what they show, keeps them fresh and runs their actions.
/// </summary>
public sealed partial class WGDenPanelSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private EuiManager _euis = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGDenEventSystem _events = default!;
    [Dependency] private WGDenHomeSystem _homes = default!;
    [Dependency] private WGDenShopSystem _shops = default!;
    [Dependency] private WGDenSystem _den = default!;
    [Dependency] private WGGateSystem _gates = default!;
    [Dependency] private WGShardLoadSystem _load = default!;
    [Dependency] private WGShardSystem _shards = default!;

    private static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(2);
    private static readonly SpriteSpecifier VerbIcon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/settings.svg.192dpi.png"));

    private readonly Dictionary<ICommonSession, WGDenPanelEui> _panels = new();
    private TimeSpan _refreshTimer;

    /// <summary>The panels that are open, one for each admin.</summary>
    public IReadOnlyCollection<WGDenPanelEui> Panels => _panels.Values;

    /// <summary>Whether this server has a Wolfden. Without one the window only says so.</summary>
    public bool Enabled => _cfg.GetCVar(WGDenCVars.Enabled) && _cfg.GetCVar(WGShardCVars.Enabled);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnGetVerbs);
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

        _refreshTimer += TimeSpan.FromSeconds(frameTime);
        if (_refreshTimer >= RefreshEvery)
            RefreshAll();
    }

    /// <summary>Sends every open panel what has changed.</summary>
    public void RefreshAll()
    {
        _refreshTimer = TimeSpan.Zero;
        ForgetRows();
        foreach (var panel in _panels.Values.ToArray())
        {
            panel.Refresh();
        }
    }

    /// <summary>
    /// Opens the panel for an admin, or brings the one they have open to the front. A new one with no zone named starts on the
    /// zone the admin is in.
    /// </summary>
    public void Open(ICommonSession admin, WGDenPanelPage page = WGDenPanelPage.Zones, Guid? zone = null)
    {
        if (!_admin.HasAdminFlag(admin, WGDenPanelPermissions.Base))
            return;

        if (!_panels.TryGetValue(admin, out var panel))
        {
            panel = new WGDenPanelEui(this);
            _euis.OpenEui(panel, admin);
            zone ??= ZoneAt(admin.AttachedEntity)?.Id;
        }

        // Not from the panel's Opened: the client hears of the window only after that has run.
        panel.Show(page, zone);
    }

    /// <summary>The zone somebody or something is in.</summary>
    public WGShard? ZoneAt(EntityUid? uid)
    {
        return uid is { } at && TryComp(at, out TransformComponent? xform) && xform.MapUid is { } map && _shards.TryGetShard(map, out var shard) ? shard : null;
    }

    public void PanelOpened(WGDenPanelEui panel)
    {
        _panels[panel.Player] = panel;
    }

    public void PanelClosed(WGDenPanelEui panel)
    {
        if (_panels.TryGetValue(panel.Player, out var open) && open == panel)
            _panels.Remove(panel.Player);
    }

    /// <summary>The flags an admin holds right now; none while de-adminned.</summary>
    public AdminFlags Flags(ICommonSession admin)
    {
        return _admin.GetAdminData(admin) is { Active: true } data ? data.Flags : AdminFlags.None;
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (!_panels.TryGetValue(args.Player, out var panel))
            return;

        if (_admin.HasAdminFlag(args.Player, WGDenPanelPermissions.Base))
            panel.Refresh();
        else
            panel.Close();
    }

    /// <summary>Anything in a zone leads to it: a person, the stone, or whatever stands on its ground.</summary>
    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (!Enabled || !TryComp<ActorComponent>(args.User, out var actor) || !_admin.HasAdminFlag(actor.PlayerSession, WGDenPanelPermissions.Base) || ZoneAt(args.Target) is not { } shard)
            return;

        var player = actor.PlayerSession;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-den-panel-verb"),
            Message = Loc.GetString("wg-den-panel-verb-message", ("zone", _homes.NameOf(shard))),
            Category = VerbCategory.Admin,
            Icon = VerbIcon,
            Act = () => Open(player, zone: shard.Id),
            Impact = LogImpact.Low,
        });
    }
}
