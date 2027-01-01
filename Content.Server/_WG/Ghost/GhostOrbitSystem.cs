using System.Numerics;
using Content.Server._WG.PlanetPois;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Dragon;
using Content.Server.Nuke;
using Content.Server.Roles.Jobs;
using Content.Server.Tesla.Components;
using Content.Server.Warps;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Evolution;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nuke;
using Content.Shared.Roles;
using Content.Shared.Singularity.Components;
using Content.Shared.StatusIcon;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.Ghost;

/// <summary>Server cvars for <see cref="GhostOrbitSystem"/>.</summary>
[CVarDefs]
public sealed class WGGhostOrbitCVars
{
    /// <summary>
    /// Seconds one built orbit list serves every ghost who asks, admins and others apart and with or without NPCs; 0
    /// builds one per request. Each build walks every mob in the world, and every open menu asks every 5 s.
    /// </summary>
    public static readonly CVarDef<float> ShareSeconds =
        CVarDef.Create("wg.ghost.orbit_share_seconds", 4f, CVar.SERVERONLY);
}

/// <summary>
/// Builds the categorised target list for the ghost orbit menu and handles orbit requests.
/// </summary>
public sealed partial class GhostOrbitSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private Content.Shared.Access.Systems.SharedIdCardSystem _idCards = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private FollowerSystem _follower = default!;
    [Dependency] private JobSystem _jobs = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedXenoHiveSystem _hives = default!;
    [Dependency] private TransformSystem _transform = default!;

    private EntityQuery<GhostComponent> _ghostQuery;

    private float _shareSeconds;

    /// <summary>
    /// The last list built for ordinary ghosts [0] and admins [1], and for each with the NPCs in it [2, 3], with no
    /// viewer left out.
    /// </summary>
    private readonly OrbitList?[] _shared = new OrbitList?[4];

    public override void Initialize()
    {
        base.Initialize();

        _ghostQuery = GetEntityQuery<GhostComponent>();

        SubscribeNetworkEvent<GhostOrbitRequestEvent>(OnRequest);
        SubscribeNetworkEvent<GhostOrbitWarpEvent>(OnWarp);
        SubscribeNetworkEvent<GhostOrbitLayerEvent>(OnLayer);
        SubscribeNetworkEvent<GhostOrbitWatchRequestEvent>(OnWatchRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Array.Clear(_shared));
        Subs.CVar(_cfg, WGGhostOrbitCVars.ShareSeconds, OnShareSeconds, true);
    }

    /// <summary>A list built under the old setting isn't kept for the new one.</summary>
    private void OnShareSeconds(float value)
    {
        _shareSeconds = value;
        Array.Clear(_shared);
    }

    private void OnRequest(GhostOrbitRequestEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { Valid: true } viewer || !_ghostQuery.HasComp(viewer))
            return;

        var isAdmin = _admin.IsAdmin(viewer);
        var list = SharedList(viewer, isAdmin, msg.Npcs);

        EntityManager.System<Content.Server._WG.NpcCrew.Systems.WGCrewUiDiagnosticsSystem>().Reply("ghost", args.SenderSession, list.Targets.Count);
        var reply = new GhostOrbitTargetsEvent(list.Targets, burrowedLarva: _hives.GetBurrowedLarva())
        {
            Npcs = list.Npcs,
            NpcsListed = msg.Npcs,
            Admin = isAdmin,
            Notices = MissedBy(args.SenderSession.UserId),
        };
        RaiseNetworkEvent(reply, args.SenderSession.Channel);
    }

    /// <summary>Answers a folded menu about the one target it still shows.</summary>
    private void OnWatchRequest(GhostOrbitWatchRequestEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { Valid: true } viewer || !_ghostQuery.HasComp(viewer))
            return;

        var isAdmin = _admin.IsAdmin(viewer);
        GhostOrbitTarget? target = TryGetEntity(msg.Target, out var uid) ? BuildTarget(uid.Value, isAdmin) : null;
        target = WithoutHidden(args.SenderSession.UserId, target, isAdmin);
        var hull = target is { Hull.Valid: true } known && known.Hull != known.Entity && TryGetEntity(known.Hull, out var grid) ? HullName(grid.Value) : null;
        RaiseNetworkEvent(new GhostOrbitWatchEvent(msg.Target, target, hull, isAdmin), args.SenderSession.Channel);
    }

    /// <summary>The targets of <see cref="SharedList"/>.</summary>
    public List<GhostOrbitTarget> SharedTargets(EntityUid viewer, bool isAdmin, bool npcs = true)
    {
        return SharedList(viewer, isAdmin, npcs).Targets;
    }

    /// <summary>
    /// What <see cref="Build"/> gives the viewer, from one list shared by every ghost of the same kind for
    /// <see cref="WGGhostOrbitCVars.ShareSeconds"/>. A shared list leaves out only the viewer, as a fresh one would. What is
    /// happening is looked up for every answer: it is few rows, and a ship that hides may be in none of them any more.
    /// </summary>
    private OrbitList SharedList(EntityUid viewer, bool isAdmin, bool npcs)
    {
        if (_shareSeconds <= 0f)
        {
            var fresh = Build(viewer, isAdmin, npcs);
            return fresh with { Targets = WithoutHidden(viewer, fresh.Targets, isAdmin) };
        }

        var slot = (isAdmin ? 1 : 0) + (npcs ? 2 : 0);
        var now = _timing.CurTime;
        if (_shared[slot] is not { } list || now - list.At >= TimeSpan.FromSeconds(_shareSeconds) || now < list.At)
        {
            list = Build(EntityUid.Invalid, isAdmin, npcs);
            _shared[slot] = list;
        }

        var self = GetNetEntity(viewer);
        var copy = new List<GhostOrbitTarget>(list.Targets.Count);
        AddInterests(copy, new HashSet<EntityUid> { viewer }, isAdmin);
        foreach (var target in list.Targets)
        {
            if (target.Entity != self && target.Category != GhostOrbitCategory.Interest)
                copy.Add(target);
        }

        return new OrbitList(WithoutHidden(viewer, copy, isAdmin), list.Npcs, list.At);
    }

    /// <summary>Everything the viewer can orbit, each with its faction, place and hull for the menu's groups.</summary>
    public List<GhostOrbitTarget> BuildTargets(EntityUid viewer, bool isAdmin, bool npcs = true)
    {
        return Build(viewer, isAdmin, npcs).Targets;
    }

    private OrbitList Build(EntityUid viewer, bool isAdmin, bool npcs)
    {
        BeginGrouping();
        var targets = new List<GhostOrbitTarget>();

        // Events keep a set of their own: whoever is in one still belongs in the list of people or ships.
        AddInterests(targets, new HashSet<EntityUid> { viewer }, isAdmin);

        var seen = new HashSet<EntityUid> { viewer };
        var npcCount = AddMobs(targets, seen, isAdmin, npcs);
        AddSessions(targets, seen, isAdmin);
        AddShips(targets, seen, isAdmin);
        AddPlanetPois(targets, seen, isAdmin);
        AddWarpPoints(targets, seen, isAdmin);
        AddHeldPlaces(targets, seen, isAdmin);
        AddPlaces(targets, seen, isAdmin);
        LinkOwners(targets, isAdmin);
        CountPlanets(targets, isAdmin);
        return new OrbitList(targets, npcCount, _timing.CurTime);
    }

    /// <summary>One entity as the list would have it now, without building the list. Null when the viewer can't orbit it.</summary>
    public GhostOrbitTarget? BuildTarget(EntityUid uid, bool isAdmin)
    {
        if (!TryComp(uid, out TransformComponent? xform) || !Listable(uid, xform, MetaData(uid)))
            return null;

        RefreshGrouping();
        if (_ghostQuery.HasComp(uid) || !HasComp<MobStateComponent>(uid) && HasComp<ActorComponent>(uid))
            return TryComp<ActorComponent>(uid, out var actor) ? SessionTarget(actor.PlayerSession, uid, isAdmin) : null;

        if (TryComp<MobStateComponent>(uid, out var mobState))
        {
            var mindId = CompOrNull<MindContainerComponent>(uid)?.Mind;
            var mind = CompOrNull<MindComponent>(mindId);
            var category = MobCategory(uid, mobState, mind, CompOrNull<XenoComponent>(uid));
            return category is { } known ? MobTarget(uid, known, mindId, mind, isAdmin) : null;
        }

        if (IsShip(uid))
            return isAdmin || !HullHidden(uid) ? LinkOwner(ShipTarget(uid, xform, isAdmin), isAdmin) : null;

        return OtherTarget(uid, xform, isAdmin);
    }

    private void OnWarp(GhostOrbitWarpEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { Valid: true } ghost || !_ghostQuery.HasComp(ghost))
            return;

        var target = GetEntity(msg.Target);
        if (!Exists(target) || target == ghost)
            return;

        // Hive announcements speak as the hive itself, which lives in nullspace; warping there loses the ghost.
        if (Transform(target).MapUid == null || _hides.Hides(args.SenderSession.UserId, target))
            return;

        var isAdmin = _admin.IsAdmin(ghost);
        // A site's signal hangs over it on the orbit layer; the ghost goes down to the site itself.
        if (TryComp<WGPoiSignalComponent>(target, out var signal))
        {
            if (TerminatingOrDeleted(signal.Ground))
                return;

            _adminLog.Add(LogType.GhostWarp, $"{ToPrettyString(ghost)} ghost warped to {ToPrettyString(target)}");
            Teleport(ghost, new EntityCoordinates(signal.Ground, new Vector2(signal.Origin.X + 0.5f, signal.Origin.Y + 0.5f)), msg.Target, args.SenderSession);
            return;
        }

        TryComp<WarpPointComponent>(target, out var warp);
        RefreshGrouping();
        if (!isAdmin && (warp is { AdminOnly: true } || (_ghostQuery.HasComp(target) && _admin.IsAdmin(target))
                || !Listable(target, Transform(target), MetaData(target)) || HasComp<MapGridComponent>(target) && HullHidden(target)))
        {
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ghost):player} tried to orbit admin-only {ToPrettyString(target)}");
            return;
        }

        _adminLog.Add(LogType.GhostWarp, $"{ToPrettyString(ghost)} ghost warped to {ToPrettyString(target)}");

        if (warp is not { Follow: false })
        {
            _follower.StartFollowingEntity(ghost, target);

            // A grid's origin can lie off its hull; sit the ghost in the middle of it.
            if (TryComp<MapGridComponent>(target, out var grid) && Transform(ghost).ParentUid == target)
                _transform.SetLocalPosition(ghost, grid.LocalAABB.Center);
            return;
        }

        Teleport(ghost, Transform(target).Coordinates, msg.Target, args.SenderSession);
    }

    /// <summary>Puts a ghost down at a target that isn't followed, and tells its client, which has no follow to see it by.</summary>
    private void Teleport(EntityUid ghost, EntityCoordinates coordinates, NetEntity target, ICommonSession session)
    {
        // It would go on counting as an orbit of whatever the ghost left.
        if (TryComp<FollowerComponent>(ghost, out var follower))
            _follower.StopFollowingEntity(ghost, follower.Following, deparent: false);

        var xform = Transform(ghost);
        _transform.SetCoordinates(ghost, xform, coordinates);
        _transform.AttachToGridOrMap(ghost, xform);
        if (TryComp<PhysicsComponent>(ghost, out var physics))
            _physics.SetLinearVelocity(ghost, Vector2.Zero, body: physics);
        RaiseNetworkEvent(new GhostOrbitArrivedEvent(target), session.Channel);
    }
    /// <summary>
    /// Radio chat is sent without a source so listeners can't unmask voices. Ghosts get a copy that names the
    /// speaker, which gives them an orbit link in chat.
    /// </summary>
    public ChatMessage AddRadioSource(EntityUid listener, ChatMessage msg, EntityUid source)
    {
        if (!_ghostQuery.HasComp(listener) || !Exists(source))
            return msg;

        return new ChatMessage(msg.Channel, msg.Message, msg.WrappedMessage, GetNetEntity(source), msg.SenderKey,
            msg.HideChat, msg.MessageColorOverride, msg.AudioPath, msg.AudioVolume)
        {
            WgRadioChannel = msg.WgRadioChannel,
            WgAnnouncer = msg.WgAnnouncer,
        };
    }

    private void AddInterests(List<GhostOrbitTarget> targets, HashSet<EntityUid> seen, bool isAdmin)
    {
        AddInterest<GhostInterestComponent>(targets, seen, isAdmin, null);
        AddGameModeInterests(targets, seen, isAdmin);
        AddInterest<SingularityComponent>(targets, seen, isAdmin, "wg-ghost-orbit-interest-singularity");
        AddInterest<TeslaEnergyBallComponent>(targets, seen, isAdmin, "wg-ghost-orbit-interest-tesla");
        AddInterest<NukeComponent>(targets, seen, isAdmin, "wg-ghost-orbit-interest-nuke");
        AddInterest<DragonRiftComponent>(targets, seen, isAdmin, "wg-ghost-orbit-interest-rift");
        AddLiveEvents(targets, isAdmin);
    }

    private void AddInterest<T>(List<GhostOrbitTarget> targets, HashSet<EntityUid> seen, bool isAdmin, LocId? kind)
        where T : IComponent
    {
        var query = AllEntityQuery<T, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var meta))
        {
            if (!Listable(uid, xform, meta) || !InterestActive(uid) || !seen.Add(uid))
                continue;

            var label = CompOrNull<GhostInterestComponent>(uid)?.Label ?? kind;
            var target = new GhostOrbitTarget
            {
                Entity = GetNetEntity(uid),
                Name = meta.EntityName,
                Category = GhostOrbitCategory.Interest,
                Detail = GameModeDetail(uid) ?? (label != null ? Loc.GetString(label) : meta.EntityPrototype?.Name),
                Prototype = meta.EntityPrototype?.ID,
                Followers = CountFollowers(uid, isAdmin),
                Urgency = InterestUrgency(uid),
                Kind = InterestKind(uid),
            };
            SetPlace(ref target, xform);
            SetHull(ref target, xform.GridUid, isAdmin);
            targets.Add(target);
        }
    }

    /// <summary>
    /// Every mob, sorted by who is driving it: players, xenos, SSD players, dead players and NPCs. NPCs are only counted
    /// unless they are asked for; returns how many there are.
    /// </summary>
    private int AddMobs(List<GhostOrbitTarget> targets, HashSet<EntityUid> seen, bool isAdmin, bool npcs)
    {
        var npcCount = 0;
        var query = EntityQueryEnumerator<MobStateComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var mobState, out var xform, out var meta))
        {
            if (_ghostQuery.HasComp(uid) || !Listable(uid, xform, meta) || seen.Contains(uid))
                continue;

            var mindId = CompOrNull<MindContainerComponent>(uid)?.Mind;
            var mind = CompOrNull<MindComponent>(mindId);
            if (MobCategory(uid, mobState, mind, CompOrNull<XenoComponent>(uid)) is not { } category)
                continue;

            if (category == GhostOrbitCategory.Npc)
            {
                npcCount++;
                if (!npcs)
                    continue;
            }

            seen.Add(uid);
            var target = MobTarget(uid, category, mindId, mind, isAdmin);
            if (isAdmin && mind?.UserId is { } user)
                NoteAccount(user, target);
            targets.Add(target);
        }

        return npcCount;
    }

    /// <summary>Which section a mob is in, or null for a mindless corpse, which is clutter.</summary>
    private GhostOrbitCategory? MobCategory(EntityUid uid, MobStateComponent mobState, MindComponent? mind, XenoComponent? xeno)
    {
        var playerOwned = mind?.UserId != null;
        var hasClient = HasComp<ActorComponent>(uid);
        if (_mobState.IsDead(uid, mobState))
            return playerOwned || hasClient ? GhostOrbitCategory.Dead : null;

        // Player-driven xenos get a section of their own; mindless ones stay with the NPCs.
        if (xeno != null && playerOwned)
            return GhostOrbitCategory.Xenonid;
        if (!hasClient)
            return playerOwned ? GhostOrbitCategory.Disconnected : GhostOrbitCategory.Npc;

        return _mobState.IsCritical(uid, mobState) ? GhostOrbitCategory.Critical : GhostOrbitCategory.Alive;
    }

    private GhostOrbitTarget MobTarget(EntityUid uid, GhostOrbitCategory category, EntityUid? mindId, MindComponent? mind, bool isAdmin)
    {
        var meta = MetaData(uid);
        var xform = Transform(uid);
        var dead = category == GhostOrbitCategory.Dead;

        string? detail = null;
        ProtoId<JobIconPrototype>? icon = null;
        var order = 0;
        if (category == GhostOrbitCategory.Xenonid && TryComp<XenoComponent>(uid, out var xeno) && _proto.TryIndex(xeno.Role, out var caste))
        {
            detail = caste.LocalizedName;
            icon = caste.Icon;

            // Queen and king first, then the highest tier down, with larvae and other tier 0 last.
            var tier = xeno.Tier;
            order = HasComp<XenoEvolutionGranterComponent>(uid) ? 0 : tier > 0 ? 4 - Math.Min(tier, 3) : 4;
        }
        else if (_jobs.MindTryGetJob(mindId, out var job))
        {
            detail = job.LocalizedName;
            icon = job.Icon;

            // As on a crew manifest: the weightiest job first.
            order = -job.RealDisplayWeight;
        }

        var target = new GhostOrbitTarget
        {
            Entity = GetNetEntity(uid),
            Name = meta.EntityName,
            Category = category,
            Detail = detail,
            Prototype = meta.EntityPrototype?.ID,
            JobIcon = icon,
            CompanyRank = _idCards.TryFindIdCard(uid, out var card) &&
                          TryComp<Content.Shared._WG.Companies.WGCompanyRankIconComponent>(card, out var rankIcon) ? rankIcon.RankId : 0,
            Damage = dead ? 1f : GetDamage(uid),
            Followers = CountFollowers(uid, isAdmin),
            Disconnected = mind?.UserId != null && !dead && !HasComp<ActorComponent>(uid),
            Order = order,
        };
        if (TryComp<Content.Shared._WG.Companies.WGCompanyIdComponent>(card, out var employer))
            (target.Company, target.CompanyTag) = (employer.Company, employer.Tag);
        if (category == GhostOrbitCategory.Npc)
            SetFaction(ref target, uid);
        else
            SetPersonFaction(ref target, uid, isAdmin);
        SetPlace(ref target, xform);

        // NPCs keep to a section of their own, so a wreck full of carp isn't a site.
        if (category != GhostOrbitCategory.Npc)
            SetHull(ref target, xform.GridUid, isAdmin);
        if (isAdmin)
            SetAccount(ref target, mind?.UserId, mindId);
        return target;
    }

    /// <summary>
    /// Ghosts, plus players attached to something that is not a mob.
    /// </summary>
    private void AddSessions(List<GhostOrbitTarget> targets, HashSet<EntityUid> seen, bool isAdmin)
    {
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { Valid: true } attached || seen.Contains(attached))
                continue;

            if (!Listable(attached, Transform(attached), MetaData(attached)) || SessionTarget(session, attached, isAdmin) is not { } target)
                continue;

            seen.Add(attached);
            if (isAdmin)
                NoteAccount(session.UserId, target);
            targets.Add(target);
        }
    }

    /// <summary>A player's ghost, or whatever else they are attached to. Null for an admin's ghost, unless the viewer is one too.</summary>
    private GhostOrbitTarget? SessionTarget(ICommonSession session, EntityUid attached, bool isAdmin)
    {
        var isGhost = _ghostQuery.HasComp(attached);
        var adminGhost = isGhost && _admin.IsAdmin(session);
        if (adminGhost && !isAdmin)
            return null;

        var meta = MetaData(attached);
        var xform = Transform(attached);
        var target = new GhostOrbitTarget
        {
            Entity = GetNetEntity(attached),
            Name = meta.EntityName,
            Category = isGhost ? GhostOrbitCategory.Ghost : GhostOrbitCategory.Alive,
            Detail = adminGhost ? Loc.GetString("wg-ghost-orbit-admin-ghost") : null,
            Prototype = meta.EntityPrototype?.ID,
            Followers = CountFollowers(attached, isAdmin),
            AdminOnly = adminGhost,
        };
        SetPlace(ref target, xform);

        // A ghost over a ship isn't aboard it.
        if (!isGhost)
        {
            SetPersonFaction(ref target, attached, isAdmin);
            SetHull(ref target, xform.GridUid, isAdmin);
        }

        if (isAdmin)
            SetAccount(ref target, session.UserId, null);
        return target;
    }

    /// <summary>One entry per ship, however many warp points it carries, and none for a hull only admins may warp to.</summary>
    private void AddShips(List<GhostOrbitTarget> targets, HashSet<EntityUid> seen, bool isAdmin)
    {
        var query = AllEntityQuery<MapGridComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var meta))
        {
            if (!IsShip(uid) || !Listable(uid, xform, meta) || !isAdmin && HullHidden(uid) || !seen.Add(uid))
                continue;

            targets.Add(ShipTarget(uid, xform, isAdmin));
        }
    }

    private GhostOrbitTarget ShipTarget(EntityUid uid, TransformComponent xform, bool isAdmin)
    {
        var target = new GhostOrbitTarget
        {
            Entity = GetNetEntity(uid),
            Name = Name(uid),
            Category = GhostOrbitCategory.Ship,
            Followers = CountFollowers(uid, isAdmin),
            AdminOnly = HullHidden(uid),
            Hull = GetNetEntity(uid),
            OwnerName = CompOrNull<ShuttleDeedComponent>(uid)?.ShuttleOwner,
            Condition = ShipCondition(uid),
        };
        SetFaction(ref target, uid);
        SetPlace(ref target, xform);
        target.Position = HullCentre(uid, xform);
        if (isAdmin && TryComp<ShipOwnershipComponent>(uid, out var ownership))
            SetAccount(ref target, ownership.OwnerUserId, null);
        return target;
    }

    /// <summary>One entry per planetary site, by its real name, for every ghost.</summary>
    private void AddPlanetPois(List<GhostOrbitTarget> targets, HashSet<EntityUid> seen, bool isAdmin)
    {
        // Each world by its orbit map, which holds the signals.
        var worlds = new Dictionary<EntityUid, string>();
        var bodies = AllEntityQuery<WGSectorPlanetComponent, MetaDataComponent>();
        while (bodies.MoveNext(out _, out var body, out var bodyMeta))
        {
            if (TryGetEntity(body.OrbitMap, out var orbit))
                worlds[orbit.Value] = bodyMeta.EntityName;
        }

        var query = AllEntityQuery<WGPoiSignalComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var signal, out var xform, out var meta))
        {
            if (!Listable(uid, xform, meta) || TerminatingOrDeleted(signal.Ground) || !seen.Add(uid))
                continue;

            var target = new GhostOrbitTarget
            {
                Entity = GetNetEntity(uid),
                Name = Loc.GetString(signal.Name),
                Category = GhostOrbitCategory.PlanetPoi,
                Section = SectionOf(WGGhostPlaceKind.PlanetSite),
                Detail = xform.MapUid is { } map ? worlds.GetValueOrDefault(map) : null,
                Followers = CountFollowers(uid, isAdmin),
            };
            SetPlace(ref target, xform);
            targets.Add(target);
        }
    }

    /// <summary>
    /// Skips nullspace and paused maps (cryo storage, shipyard previews).
    /// </summary>
    private static bool Listable(EntityUid uid, TransformComponent xform, MetaDataComponent meta)
    {
        return xform.MapID != MapId.Nullspace && !meta.EntityPaused && meta.EntityLifeStage < EntityLifeStage.Terminating;
    }

    private float? GetDamage(EntityUid uid)
    {
        if (!TryComp<DamageableComponent>(uid, out var damageable)
            || !_thresholds.TryGetDeadThreshold(uid, out var threshold)
            || threshold.Value <= 0)
            return null;

        return Math.Clamp(damageable.TotalDamage.Float() / threshold.Value.Float(), 0f, 1f);
    }

    private int CountFollowers(EntityUid uid, bool isAdmin)
    {
        if (!TryComp<FollowedComponent>(uid, out var followed))
            return 0;

        var count = 0;
        foreach (var follower in followed.Following)
        {
            if (_ghostQuery.HasComp(follower) && (isAdmin || !_admin.IsAdmin(follower)))
                count++;
        }

        return count;
    }

    /// <summary>One built list: the targets, how many NPCs there are and when it was built.</summary>
    private sealed record OrbitList(List<GhostOrbitTarget> Targets, int Npcs, TimeSpan At);
}
