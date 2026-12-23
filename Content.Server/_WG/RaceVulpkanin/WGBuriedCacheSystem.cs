using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Parallax;
using Content.Shared._WG.RaceVulpkanin;
using Content.Shared.Burial.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.PAI;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Storage;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>
/// A small bundle buried in soft planet ground: dug with paws, filled, covered, and found again by nose, by a close
/// look or with a shovel. It is only dug where the ground lasts the round, its tile is kept when the terrain round
/// it unloads, and whatever would take the ground away leaves the contents lying there.
/// </summary>
public sealed partial class WGBuriedCacheSystem : EntitySystem
{
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGNoseSystem _nose = default!;
    [Dependency] private WGSoftGroundSystem _ground = default!;

    private static readonly EntProtoId Hole = "WGPawHole";
    private static readonly EntProtoId Buried = "WGBuriedCache";

    /// <summary>
    /// How far a digger reaches. A hole on the next tile over is found from anywhere on the digger's own, and the far
    /// corner of that is 2.13 tiles from its middle; the rest is what a digger may shift before the digging breaks off.
    /// </summary>
    public const float Reach = 2.5f;

    /// <summary>Tiles from which a digger standing still smells its own cache.</summary>
    public const float OwnRange = 8f;

    /// <summary>Tiles from which sniffing the ground finds anyone's.</summary>
    public const float SniffRange = 5f;

    /// <summary>Each player's one hole or cache, whichever body they are in.</summary>
    private readonly Dictionary<NetUserId, EntityUid> _players = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPawDiggerComponent, WGPawDigEvent>(OnDig);
        SubscribeLocalEvent<WGPawDiggerComponent, WGCacheDigDoAfterEvent>(OnDug);
        SubscribeLocalEvent<WGPawDiggerComponent, WGNoseSettledEvent>(OnSettled);
        SubscribeLocalEvent<WGPawDiggerComponent, WGGroundSniffedEvent>(OnGroundSniffed);
        SubscribeLocalEvent<WGPawHoleComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<WGPawHoleComponent, WGCacheCoverDoAfterEvent>(OnCovered);
        SubscribeLocalEvent<WGPawHoleComponent, AnchorStateChangedEvent>(OnHoleLoosened);
        SubscribeLocalEvent<WGBuriedCacheComponent, ContainerIsInsertingAttemptEvent>(OnBuriedInsertAttempt);
        SubscribeLocalEvent<WGBuriedCacheComponent, InteractUsingEvent>(OnShovel);
        SubscribeLocalEvent<WGBuriedCacheComponent, InteractHandEvent>(OnTouched);
        SubscribeLocalEvent<WGBuriedCacheComponent, WGCacheOpenDoAfterEvent>(OnOpened);
        SubscribeLocalEvent<WGBuriedCacheComponent, AnchorStateChangedEvent>(OnCacheLoosened);
        SubscribeLocalEvent<WGBuriedCacheComponent, EntityTerminatingEvent>(OnCacheTerminating);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _players.Clear());
    }

    #region Digging

    private void OnDig(Entity<WGPawDiggerComponent> ent, ref WGPawDigEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_ground.TryGetGround(ent, out var ground, out var tile))
        {
            _popup.PopupEntity(Loc.GetString("wg-dig-no-ground"), ent, ent);
            return;
        }

        if (FindNear<WGPawHoleComponent>(ground, tile, ent) is { } hole)
        {
            if (!IsOwn(ent, hole))
            {
                _popup.PopupEntity(Loc.GetString("wg-cache-not-yours"), hole, ent);
                return;
            }

            if (Start(ent, ent.Comp.CacheCoverDelay, new WGCacheCoverDoAfterEvent(), hole))
                _popup.PopupEntity(Loc.GetString("wg-cache-cover-start"), ent, ent);
            return;
        }

        if (FindNear<WGBuriedCacheComponent>(ground, tile, ent) is { } cache)
        {
            if (Start(ent, ent.Comp.CacheDigDelay, new WGCacheOpenDoAfterEvent(), cache))
                _popup.PopupEntity(Loc.GetString("wg-cache-open-start"), ent, ent);
            return;
        }

        if (Refusal(ent, ground, tile) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        if (Start(ent, ent.Comp.CacheDigDelay, new WGCacheDigDoAfterEvent(), ent))
            _popup.PopupEntity(Loc.GetString("wg-cache-dig-start"), ent, ent);
    }

    /// <summary>Why no hole can be dug on a tile, or null if one can.</summary>
    private string? Refusal(Entity<WGPawDiggerComponent> ent, Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile)
    {
        if (!TerminatingOrDeleted(CacheOf(ent)))
            return "wg-cache-already";

        // Someone else may have finished one here since the digging began.
        if (FindNear<WGPawHoleComponent>(ground, tile) != null || FindNear<WGBuriedCacheComponent>(ground, tile) != null)
            return "wg-cache-spot-taken";

        if (!_ground.Lasts(ground))
            return "wg-cache-ground-passing";

        return _ground.CanDig(ground, tile) ? null : "wg-dig-too-hard";
    }

    private bool Start(Entity<WGPawDiggerComponent> ent, TimeSpan delay, DoAfterEvent done, EntityUid target)
    {
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, delay, done, target, target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                DistanceThreshold = Reach,
            }))
            return false;

        _audio.PlayPvs(ent.Comp.DigSound, ent);
        return true;
    }

    private void OnDug(Entity<WGPawDiggerComponent> ent, ref WGCacheDigDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!_ground.TryGetGround(ent, out var ground, out var tile))
            return;

        if (Refusal(ent, ground, tile) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        // Kept from here on: the terrain neither unloads this tile nor grows anything on it.
        _biome.WgPinTiles((ground.Owner, ground.Comp1), new[] { tile });
        var hole = SpawnAttachedTo(Hole, _map.GridTileToLocal(ground.Owner, ground.Comp2, tile));
        var comp = Comp<WGPawHoleComponent>(hole);
        comp.Digger = ent;
        comp.Player = CompOrNull<ActorComponent>(ent)?.PlayerSession.UserId;
        SetCache((hole, comp), hole);
        _popup.PopupEntity(Loc.GetString("wg-cache-dug"), ent, ent);
    }

    /// <summary>The hole or cache a digger has: their player's, or the body's own if nobody plays it.</summary>
    private EntityUid? CacheOf(Entity<WGPawDiggerComponent> ent)
    {
        if (!TryComp<ActorComponent>(ent, out var actor))
            return ent.Comp.Cache;

        return _players.TryGetValue(actor.PlayerSession.UserId, out var cache) ? cache : null;
    }

    private void SetCache(Entity<WGPawHoleComponent> hole, EntityUid cache)
    {
        if (hole.Comp.Player is { } player)
            _players[player] = cache;
        else if (TryComp<WGPawDiggerComponent>(hole.Comp.Digger, out var digger))
            digger.Cache = cache;
    }

    private bool IsOwn(EntityUid digger, Entity<WGPawHoleComponent> hole)
    {
        return hole.Comp.Player is { } player
            ? CompOrNull<ActorComponent>(digger)?.PlayerSession.UserId == player
            : hole.Comp.Digger == digger;
    }

    #endregion

    #region The open hole

    private void OnInsertAttempt(Entity<WGPawHoleComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == StorageComponent.ContainerId
            && (args.Container.ContainedEntities.Count >= ent.Comp.MaxItems && !args.Container.Contains(args.EntityUid) || HoldsSomeone(args.EntityUid)))
            args.Cancel();
    }

    private void OnBuriedInsertAttempt(Entity<WGBuriedCacheComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        // Covering puts things in past this. Nothing else may, such as whatever hatches from an egg down there.
        args.Cancel();
    }

    /// <summary>
    /// Whether an item is, or has anywhere in it, a creature or something a player is in or could come to be in. Nobody
    /// can be buried.
    /// </summary>
    private bool HoldsSomeone(EntityUid uid)
    {
        if (HasComp<MobStateComponent>(uid)
            || HasComp<MindContainerComponent>(uid)
            || HasComp<GhostRoleComponent>(uid)
            || HasComp<GhostTakeoverAvailableComponent>(uid)
            || HasComp<ToggleableGhostRoleComponent>(uid)
            || HasComp<GhostRoleMobSpawnerComponent>(uid)
            || HasComp<PAIComponent>(uid)
            || HasComp<BrainComponent>(uid)
            || HasComp<BorgBrainComponent>(uid)
            || HasComp<MMIComponent>(uid))
            return true;

        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HoldsSomeone(child))
                return true;
        }

        return false;
    }

    private void OnCovered(Entity<WGPawHoleComponent> ent, ref WGCacheCoverDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !TryComp<StorageComponent>(ent, out var storage))
            return;

        args.Handled = true;

        // Checked again: a bag in the hole can have been filled since it went in.
        var items = storage.Container.ContainedEntities.Where(item => !HoldsSomeone(item)).ToArray();
        var leftOut = items.Length < storage.Container.ContainedEntities.Count;
        var where = Transform(ent).Coordinates;
        QueueDel(ent);
        if (items.Length == 0)
        {
            _containers.EmptyContainer(storage.Container, true, where);
            _popup.PopupEntity(Loc.GetString(leftOut ? "wg-cache-left-out" : "wg-cache-filled-in"), args.User, args.User);
            return;
        }

        var buried = SpawnAttachedTo(Buried, where);
        Comp<WGBuriedCacheComponent>(buried).Digger = ent.Comp.Digger;
        var cache = _containers.EnsureContainer<Container>(buried, WGBuriedCacheComponent.ContainerId);
        foreach (var item in items)
        {
            _containers.Insert(item, cache, force: true);
        }

        // Anything the ground didn't take stays on top of it.
        _containers.EmptyContainer(storage.Container, true, where);
        SetCache(ent, buried);
        _popup.PopupEntity(Loc.GetString(leftOut ? "wg-cache-covered-left-out" : "wg-cache-covered"), args.User, args.User, PopupType.Medium);
        _adminLog.Add(LogType.Storage, LogImpact.Low,
            $"{ToPrettyString(args.User):player} buried {string.Join(", ", items.Select(item => ToPrettyString(item).ToString()))} at {where}");
    }

    private void OnHoleLoosened(Entity<WGPawHoleComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored || args.Detaching || args.Reanchoring || TerminatingOrDeleted(ent) || !TryComp<StorageComponent>(ent, out var storage))
            return;

        _containers.EmptyContainer(storage.Container, true, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    #endregion

    #region The buried cache

    private void OnShovel(Entity<WGBuriedCacheComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<ShovelComponent>(args.Used, out var shovel))
            return;

        args.Handled = true;
        var delay = ent.Comp.ShovelDelay / Math.Max(shovel.SpeedModifier, 0.1f);
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, delay, new WGCacheOpenDoAfterEvent(), ent, ent, args.Used)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return;

        _popup.PopupEntity(Loc.GetString("wg-cache-open-start"), args.User, args.User);
    }

    private void OnTouched(Entity<WGBuriedCacheComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString(HasComp<WGPawDiggerComponent>(args.User) ? "wg-cache-use-paws" : "wg-cache-use-shovel"), ent, args.User);
    }

    private void OnOpened(Entity<WGBuriedCacheComponent> ent, ref WGCacheOpenDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var items = Unearth(ent);
        _popup.PopupEntity(Loc.GetString("wg-cache-opened"), args.User, args.User);
        _adminLog.Add(LogType.Storage, LogImpact.Low,
            $"{ToPrettyString(args.User):player} dug up {string.Join(", ", items.Select(item => ToPrettyString(item).ToString()))} buried by {ToPrettyString(ent.Comp.Digger)}");
    }

    private void OnCacheLoosened(Entity<WGBuriedCacheComponent> ent, ref AnchorStateChangedEvent args)
    {
        // The ground went out from under it: a shaft, a blast. What was in it is left there.
        if (!args.Anchored && !args.Detaching && !args.Reanchoring && !TerminatingOrDeleted(ent))
            Unearth(ent);
    }

    private void OnCacheTerminating(Entity<WGBuriedCacheComponent> ent, ref EntityTerminatingEvent args)
    {
        // Only an admin deletes a world mid-round, but the digger should hear of it.
        if (_ticker.RunLevel != GameRunLevel.InRound || TerminatingOrDeleted(ent.Comp.Digger)
            || !_containers.TryGetContainer(ent, WGBuriedCacheComponent.ContainerId, out var cache) || cache.ContainedEntities.Count == 0)
            return;

        _popup.PopupEntity(Loc.GetString("wg-cache-lost"), ent.Comp.Digger, ent.Comp.Digger, PopupType.LargeCaution);
    }

    /// <summary>Leaves the contents on the ground and removes the cache. Returns what was in it.</summary>
    private List<EntityUid> Unearth(Entity<WGBuriedCacheComponent> ent)
    {
        QueueDel(ent);
        return _containers.TryGetContainer(ent, WGBuriedCacheComponent.ContainerId, out var cache)
            ? _containers.EmptyContainer(cache, true, Transform(ent).Coordinates)
            : new List<EntityUid>();
    }

    #endregion

    #region Smelling it

    private void OnSettled(Entity<WGPawDiggerComponent> ent, ref WGNoseSettledEvent args)
    {
        if (CacheOf(ent) is { } cache && HasComp<WGBuriedCacheComponent>(cache) && Distance(ent, cache) <= OwnRange)
            Show(ent, new List<EntityUid> { cache });
    }

    private void OnGroundSniffed(Entity<WGPawDiggerComponent> ent, ref WGGroundSniffedEvent args)
    {
        var found = new List<EntityUid>();
        var caches = AllEntityQuery<WGBuriedCacheComponent>();
        while (caches.MoveNext(out var uid, out _))
        {
            if (Distance(ent, uid) <= SniffRange)
                found.Add(uid);
        }

        if (found.Count == 0)
            return;

        args.Found = true;
        Show(ent, found);
        _popup.PopupEntity(Loc.GetString("wg-cache-smelled"), ent, ent);
    }

    private void Show(EntityUid nose, List<EntityUid> caches)
    {
        if (Transform(nose).MapUid is { } map)
            _nose.SendWisps(nose, WGWispKind.Cache, map, caches.Select(cache => new WGWisp(Transform(cache).LocalPosition, 1f)).ToList(), WGGroundNoseSystem.CueSeconds);
    }

    private float Distance(EntityUid from, EntityUid to)
    {
        return Transform(from).MapUid == Transform(to).MapUid
            ? (_transform.GetWorldPosition(from) - _transform.GetWorldPosition(to)).Length()
            : float.MaxValue;
    }

    /// <summary>
    /// A hole or cache on a tile, or else on one of those round it. With a digger, only one it can reach, by the same
    /// measure as the digging itself.
    /// </summary>
    private Entity<T>? FindNear<T>(Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile, EntityUid? digger = null) where T : IComponent
    {
        Entity<T>? near = null;
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            var anchored = _map.GetAnchoredEntities(ground.Owner, ground.Comp2, tile + new Vector2i(x, y));
            while (anchored.MoveNext(out var uid))
            {
                if (!TryComp<T>(uid.Value, out var comp) || TerminatingOrDeleted(uid.Value) || near != null && (x != 0 || y != 0))
                    continue;

                if (digger is { } user && !_interaction.InRangeUnobstructed(user, uid.Value, Reach))
                    continue;

                near = new Entity<T>(uid.Value, comp);
            }
        }

        return near;
    }

    #endregion
}
