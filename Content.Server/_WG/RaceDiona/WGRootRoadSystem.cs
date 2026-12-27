using System.Linq;
using System.Numerics;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Dormancy;
using Content.Server._WG.Numob;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.PlanetSignals;
using Content.Server._WG.RaceVulpkanin;
using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Parallax;
using Content.Server.Speech;
using Content.Server.Speech.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Actions;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Jittering;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// The root road: a Diona plants cuttings of itself in a world's open soil, and once they are trees it can sink into the
/// ground at one and come up beside another. Anyone can knock on a tree and be heard by the Diona it belongs to.
/// </summary>
public sealed partial class WGRootRoadSystem : EntitySystem
{
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private MobHazardSystem _hazards = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private ViewSubscriberSystem _views = default!;
    [Dependency] private WGBuriedCacheSystem _caches = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WGDormancySystem _dormancy = default!;
    [Dependency] private WGSoftGroundSystem _ground = default!;

    /// <summary>How near a tree has to be to sink in at it, in tiles.</summary>
    private const float Reach = 1.6f;

    /// <summary>How often growing cuttings are looked at.</summary>
    private static readonly TimeSpan GrowEvery = TimeSpan.FromSeconds(5);

    private static readonly Vector2i[] Around = [new(0, -1), new(1, 0), new(-1, 0), new(0, 1), new(1, -1), new(-1, -1), new(1, 1), new(-1, 1)];

    /// <summary>Until when each player's road rests, whatever body they are in.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _rest = new();

    private TimeSpan _nextGrow;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRootRoadComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGRootRoadComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGRootRoadComponent, WGPlantCuttingActionEvent>(OnPlantAction);
        SubscribeLocalEvent<WGRootRoadComponent, WGPlantCuttingDoAfterEvent>(OnPlanted);
        SubscribeLocalEvent<WGRootRoadComponent, WGRootTravelDoAfterEvent>(OnTravelled);
        SubscribeLocalEvent<WGRootRoadComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGRootRoadComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGRootTravellerComponent, ComponentShutdown>(OnTravellerShutdown);

        SubscribeLocalEvent<WGRoadTreeComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGRoadTreeComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGRoadTreeComponent, ListenEvent>(OnListen);
        SubscribeLocalEvent<WGRoadTreeComponent, EntityTerminatingEvent>(OnTreeGone);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _rest.Clear());
    }

    private void OnMapInit(Entity<WGRootRoadComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGRootRoadComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextGrow)
            return;

        _nextGrow = now + GrowEvery;
        var ripe = new List<Entity<WGRoadTreeComponent>>();
        // Cuttings on ground that sleeps grow on.
        var query = AllEntityQuery<WGRoadTreeComponent>();
        while (query.MoveNext(out var uid, out var tree))
        {
            if (tree.GrowsInto != null && now >= tree.GrownAt)
                ripe.Add((uid, tree));
            else if (tree.ListensUntil != TimeSpan.Zero && now >= tree.ListensUntil)
            {
                tree.ListensUntil = TimeSpan.Zero;
                RemCompDeferred<ActiveListenerComponent>(uid);
            }
        }

        foreach (var cutting in ripe)
        {
            GrowUp(cutting);
        }
    }

    #region Whose it is

    private static NetUserId? PlayerIn(ICommonSession? session)
    {
        return session?.UserId;
    }

    private bool IsOwn(EntityUid diona, WGRoadTreeComponent tree)
    {
        return tree.Player is { } player
            ? PlayerIn(CompOrNull<ActorComponent>(diona)?.PlayerSession) == player
            : tree.Planter == diona;
    }

    /// <summary>Every tree and cutting of whoever is in this body, on every world.</summary>
    private List<Entity<WGRoadTreeComponent>> TreesOf(EntityUid diona)
    {
        var trees = new List<Entity<WGRoadTreeComponent>>();
        var query = AllEntityQuery<WGRoadTreeComponent>();
        while (query.MoveNext(out var uid, out var tree))
        {
            if (!TerminatingOrDeleted(uid) && IsOwn(diona, tree))
                trees.Add((uid, tree));
        }

        return trees;
    }

    /// <summary>The body a tree's owner is in now, if it is a Diona that is alive on the same world.</summary>
    private EntityUid? OwnerOf(Entity<WGRoadTreeComponent> tree)
    {
        var body = tree.Comp.Player is { } player
            ? _players.TryGetSessionById(player, out var session) ? session.AttachedEntity : null
            : tree.Comp.Planter;
        return body is { } owner && HasComp<WGRootRoadComponent>(owner) && !_mobState.IsDead(owner)
               && Transform(owner).MapUid is { } here && Transform(tree).MapUid is { } there
               && (here == there || _dormancy.PlanetOf(here) is { } world && world == _dormancy.PlanetOf(there))
            ? owner
            : null;
    }

    #endregion

    #region Planting

    private void OnPlantAction(Entity<WGRootRoadComponent> ent, ref WGPlantCuttingActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryPlant(ent);
    }

    /// <summary>Starts setting a cutting, or tells the Diona why it can't.</summary>
    public bool TryPlant(Entity<WGRootRoadComponent> ent)
    {
        if (!_body.CanAct(ent) || !Allow(ent, WhyNotPlant(ent, out _, out _)))
            return false;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.PlantTime, new WGPlantCuttingDoAfterEvent(), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                CancelDuplicate = false,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-diona-road-plant-start"), ent, ent);
        return true;
    }

    private bool Allow(EntityUid uid, string? refusal)
    {
        if (refusal == null)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), uid, uid);
        return false;
    }

    private string? WhyNotPlant(Entity<WGRootRoadComponent> ent, out Entity<BiomeComponent, MapGridComponent> ground, out Vector2i tile)
    {
        if (!_ground.TryGetGround(ent, out ground, out tile) || !_ground.Lasts(ground) || !IsOpenGround(ground, tile))
            return "wg-diona-road-refuse-ground";

        if (TreesOf(ent).Count >= ent.Comp.MaxTrees)
            return "wg-diona-road-refuse-many";

        if (!TryComp<BloodstreamComponent>(ent, out var blood) || _bloodstream.GetBloodLevelPercentage(ent, blood) < ent.Comp.SapFloor)
            return "wg-diona-road-refuse-sap";

        if (TryComp<ThirstComponent>(ent, out var thirst) && thirst.CurrentThirst - ent.Comp.ThirstCost < ent.Comp.ThirstFloor)
            return "wg-diona-road-refuse-water";

        return IsCrowded(ent.Comp, ground, tile) ? "wg-diona-road-refuse-near" : null;
    }

    /// <summary>Whether a tile is too near a ship, or a building or camp that was here first.</summary>
    private bool IsCrowded(WGRootRoadComponent road, Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile)
    {
        if (IsUnderGrid(ground, tile, road.ShipDistance))
            return true;

        return TryComp<WGPlanetPoiComponent>(ground, out var sites)
               && sites.Sites.Any(site => site.Bounds.Enlarged(road.SiteDistance).Contains(tile));
    }

    private bool IsUnderGrid(Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile, float around)
    {
        var grids = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(Transform(ground).MapID, new Box2(tile, tile + Vector2i.One).Enlarged(around), ref grids, approx: true, includeMap: false);
        return grids.Count > 0;
    }

    /// <summary>
    /// Whether a tile is the world's own soft ground under an open sky: no rock, water, building, hull or roof, and nothing
    /// on it that stops or harms whoever stands there.
    /// </summary>
    private bool IsOpenGround(Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile)
    {
        if (!_ground.CanDig(ground, tile) || IsUnderGrid(ground, tile, -0.05f)
            || TryComp<RoofComponent>(ground, out var roof) && _roof.IsRooved((ground, ground.Comp2, roof), tile))
            return false;

        var anchored = _map.GetAnchoredEntities(ground, ground.Comp2, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (_hazards.IsHazardEntity(uid.Value))
                return false;
        }

        return true;
    }

    private void OnPlanted(Entity<WGRootRoadComponent> ent, ref WGPlantCuttingDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!_body.CanAct(ent) || !Allow(ent, WhyNotPlant(ent, out var ground, out var tile)))
            return;

        _body.SpendSap(ent, ent.Comp.SapCost);
        if (TryComp<ThirstComponent>(ent, out var thirst))
            _thirst.ModifyThirst(ent, thirst, -ent.Comp.ThirstCost);

        var numbers = TreesOf(ent).Select(tree => tree.Comp.Number).ToHashSet();
        // From here on the terrain neither unloads this tile nor grows anything on it.
        _biome.WgPinTiles((ground.Owner, ground.Comp1), new[] { tile });
        var cutting = SpawnAttachedTo(ent.Comp.Cutting, _map.GridTileToLocal(ground.Owner, ground.Comp2, tile));
        var comp = Comp<WGRoadTreeComponent>(cutting);
        comp.Player = PlayerIn(CompOrNull<ActorComponent>(ent)?.PlayerSession);
        comp.Planter = ent;
        comp.Number = Enumerable.Range(1, ent.Comp.MaxTrees).First(number => !numbers.Contains(number));
        comp.GrownAt = _timing.CurTime + comp.GrowTime;
        _popup.PopupEntity(Loc.GetString("wg-diona-road-planted", ("minutes", (int) Math.Ceiling(comp.GrowTime.TotalMinutes))), ent, ent);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} planted {ToPrettyString(cutting):entity}");
    }

    /// <summary>A cutting becomes a tree, which shows on the radars of its world.</summary>
    private void GrowUp(Entity<WGRoadTreeComponent> cutting)
    {
        if (cutting.Comp.GrowsInto is not { } grown)
            return;

        var tree = SpawnAttachedTo(grown, Transform(cutting).Coordinates);
        var comp = Comp<WGRoadTreeComponent>(tree);
        comp.Player = cutting.Comp.Player;
        comp.Planter = cutting.Comp.Planter;
        comp.Number = cutting.Comp.Number;
        EnsureComp<WGPlanetSignalRevealedComponent>(tree).Name = Name(tree);
        if (OwnerOf((tree, comp)) is { } owner)
            _popup.PopupEntity(Loc.GetString("wg-diona-road-grown", ("tree", TreeName((tree, comp)))), owner, owner);

        // Gone without a word to its owner: it is a tree now.
        cutting.Comp.GrowsInto = null;
        cutting.Comp.Number = 0;
        QueueDel(cutting);
    }

    /// <summary>What a tree is called to its owner: its number and where it stands.</summary>
    private string TreeName(Entity<WGRoadTreeComponent> tree)
    {
        var at = _transform.GetWorldPosition(tree);
        return Loc.GetString("wg-diona-road-tree-name", ("number", tree.Comp.Number), ("x", (int) MathF.Round(at.X)), ("y", (int) MathF.Round(at.Y)));
    }

    private void OnTreeGone(Entity<WGRoadTreeComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Number > 0 && !TerminatingOrDeleted(Transform(ent).MapUid) && OwnerOf(ent) is { } owner)
            _popup.PopupEntity(Loc.GetString("wg-diona-road-lost", ("tree", TreeName(ent))), owner, owner, PopupType.MediumCaution);
    }

    #endregion

    #region Travelling

    private void OnDamaged(Entity<WGRootRoadComponent> ent, ref DamageChangedEvent args)
    {
        // A graze of cold or hunger is no fight.
        if (args.DamageDelta is { } delta && DamageSpecifier.GetPositive(delta).GetTotal() >= 1)
            ent.Comp.LastHurt = _timing.CurTime;
    }

    private void OnRejuvenate(Entity<WGRootRoadComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.LastHurt = TimeSpan.MinValue;
        if (TryComp<ActorComponent>(ent, out var actor))
            _rest.Remove(actor.PlayerSession.UserId);
    }

    /// <summary>Starts sinking in at one tree toward another, or tells the Diona why it can't.</summary>
    public bool TryTravel(Entity<WGRootRoadComponent> ent, Entity<WGRoadTreeComponent> from, Entity<WGRoadTreeComponent> to)
    {
        if (HasComp<WGRootTravellerComponent>(ent) || !_body.CanAct(ent) || !Allow(ent, WhyNotTravel(ent, from, to)))
            return false;

        if (!StartTravel(ent, ent.Comp.SinkTime, from, to, false))
            return false;

        EnsureComp<WGRootTravellerComponent>(ent).To = to;
        _popup.PopupEntity(Loc.GetString("wg-diona-road-sink", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        return true;
    }

    private bool StartTravel(Entity<WGRootRoadComponent> ent, TimeSpan time, EntityUid from, EntityUid to, bool rising)
    {
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, time,
            new WGRootTravelDoAfterEvent(GetNetEntity(from), GetNetEntity(to), rising), ent, target: from)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            MultiplyDelay = false,
            // The second starts as the first ends.
            BlockDuplicate = false,
            CancelDuplicate = false,
            DistanceThreshold = Reach + 0.4f,
        });
    }

    private string? WhyNotTravel(Entity<WGRootRoadComponent> ent, Entity<WGRoadTreeComponent> from, Entity<WGRoadTreeComponent> to)
    {
        if (TerminatingOrDeleted(from) || TerminatingOrDeleted(to) || from.Owner == to.Owner || from.Comp.GrowsInto != null || to.Comp.GrowsInto != null
            || !IsOwn(ent, from.Comp) || !IsOwn(ent, to.Comp) || Transform(from).MapUid != Transform(to).MapUid)
            return "wg-diona-road-refuse-tree";

        if (!_transform.InRange(Transform(ent).Coordinates, Transform(from).Coordinates, Reach))
            return "wg-diona-road-refuse-far";

        if (HasComp<WGRootedComponent>(ent) || !IsAlone(ent))
            return "wg-diona-road-refuse-held";

        if (_timing.CurTime < ent.Comp.LastHurt + ent.Comp.HurtWait)
            return "wg-diona-road-refuse-hurt";

        if (TryComp<ActorComponent>(ent, out var actor) && _rest.TryGetValue(actor.PlayerSession.UserId, out var rest) && _timing.CurTime < rest)
            return "wg-diona-road-refuse-rest";

        return CarriesSomeone(ent) ? "wg-diona-road-refuse-someone" : null;
    }

    /// <summary>Whether it stands by itself on the world's own ground, held and dragged by nobody.</summary>
    private bool IsAlone(EntityUid uid)
    {
        return _ground.TryGetGround(uid, out _, out _) && !(TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled);
    }

    /// <summary>Whether anyone, alive or dead, rides on it or is anywhere in what it wears and carries.</summary>
    private bool CarriesSomeone(EntityUid uid)
    {
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<MobStateComponent>(child))
                return true;
        }

        return _inventory.GetHandOrInventoryEntities(uid).Any(_caches.HoldsSomeone);
    }

    private void OnTravelled(Entity<WGRootRoadComponent> ent, ref WGRootTravelDoAfterEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (args.Cancelled || !TryGetEntity(args.From, out var fromUid) || !TryGetEntity(args.To, out var toUid)
            || !TryComp<WGRoadTreeComponent>(fromUid, out var fromComp) || !TryComp<WGRoadTreeComponent>(toUid, out var toComp)
            || !_body.CanAct(ent) || !Allow(ent, WhyNotTravel(ent, (fromUid.Value, fromComp), (toUid.Value, toComp))))
        {
            RemCompDeferred<WGRootTravellerComponent>(ent);
            return;
        }

        if (!args.Rising)
        {
            Warn(ent, (toUid.Value, toComp));
            if (!StartTravel(ent, ent.Comp.RiseTime, fromUid.Value, toUid.Value, true))
                RemCompDeferred<WGRootTravellerComponent>(ent);
            return;
        }

        if (FindRise((toUid.Value, toComp)) is not { } where)
        {
            RemCompDeferred<WGRootTravellerComponent>(ent);
            Allow(ent, "wg-diona-road-refuse-shut");
            return;
        }

        // Nothing dragged comes along.
        if (TryComp<PullerComponent>(ent, out var puller) && puller.Pulling is { } dragged && TryComp<PullableComponent>(dragged, out var pullable))
            _pulling.TryStopPull(dragged, pullable, ent);

        _popup.PopupCoordinates(Loc.GetString("wg-diona-road-gone", ("user", Identity.Entity(ent, EntityManager))), Transform(ent).Coordinates, PopupType.Medium);
        _audio.PlayPvs(ent.Comp.Creak, Transform(ent).Coordinates);
        _transform.SetCoordinates(ent, where);
        _dormancy.Invalidate();
        RemCompDeferred<WGRootTravellerComponent>(ent);
        if (TryComp<ActorComponent>(ent, out var actor))
            _rest[actor.PlayerSession.UserId] = _timing.CurTime + ent.Comp.RestTime;

        _popup.PopupEntity(Loc.GetString("wg-diona-road-rise", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} went by root road to {ToPrettyString(toUid.Value):entity} at {where}");
    }

    /// <summary>The far tree shakes for everyone near it, and the ground round it wakes for whoever is about to stand there.</summary>
    private void Warn(Entity<WGRootRoadComponent> ent, Entity<WGRoadTreeComponent> tree)
    {
        var traveller = EnsureComp<WGRootTravellerComponent>(ent);
        traveller.To = tree;
        if (TryComp<ActorComponent>(ent, out var actor) && traveller.Session == null)
        {
            traveller.Session = actor.PlayerSession;
            _views.AddViewSubscriber(tree, actor.PlayerSession);
        }

        _dormancy.Invalidate();
        _jitter.AddJitter(tree, 4f, 8f);
        _audio.PlayPvs(ent.Comp.Creak, tree);
        _popup.PopupEntity(Loc.GetString("wg-diona-road-shake", ("tree", tree.Owner)), tree, PopupType.LargeCaution);
    }

    private void OnTravellerShutdown(Entity<WGRootTravellerComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent.Comp.To))
            return;

        RemComp<JitteringComponent>(ent.Comp.To);
        if (ent.Comp.Session is { } session)
            _views.RemoveViewSubscriber(ent.Comp.To, session);
    }

    /// <summary>Open ground beside a tree that someone could have walked to from it, or null if there is none.</summary>
    private EntityCoordinates? FindRise(Entity<WGRoadTreeComponent> tree)
    {
        var xform = Transform(tree);
        if (xform.MapUid is not { } map || xform.GridUid != map || !TryComp<BiomeComponent>(map, out var biome) || !TryComp<MapGridComponent>(map, out var grid))
            return null;

        var middle = _map.TileIndicesFor(map, grid, xform.Coordinates);
        foreach (var way in Around)
        {
            var where = _map.GridTileToLocal(map, grid, middle + way);
            if (IsOpenGround((map, biome, grid), middle + way) && _interaction.InRangeUnobstructed(tree.Owner, where, 2f))
                return where;
        }

        return null;
    }

    #endregion

    #region At a tree

    private void OnGetVerbs(Entity<WGRoadTreeComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        if (ent.Comp.GrowsInto == null)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("wg-diona-road-verb-knock"),
                Message = Loc.GetString("wg-diona-road-verb-knock-message"),
                Act = () => Knock(ent, user),
            });
        }

        if (!TryComp<WGRootRoadComponent>(user, out var road) || !IsOwn(user, ent.Comp))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-diona-road-verb-wither"),
            Message = Loc.GetString("wg-diona-road-verb-wither-message"),
            Act = () => QueueDel(ent),
        });

        if (ent.Comp.GrowsInto != null)
            return;

        var category = new VerbCategory("wg-diona-road-verbs", null);
        foreach (var tree in TreesOf(user))
        {
            if (tree.Owner == ent.Owner || tree.Comp.GrowsInto != null || Transform(tree).MapUid != Transform(ent).MapUid)
                continue;

            args.Verbs.Add(new InteractionVerb
            {
                Text = TreeName(tree),
                Message = Loc.GetString("wg-diona-road-verb-travel-message"),
                Category = category,
                Act = () => TryTravel((user, road), ent, tree),
            });
        }
    }

    /// <summary>Knocks on a tree, which then listens for a while on behalf of its owner.</summary>
    public void Knock(Entity<WGRoadTreeComponent> ent, EntityUid user)
    {
        if (_timing.CurTime < ent.Comp.ListensUntil)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-road-knock-again"), ent, user);
            return;
        }

        ent.Comp.Knocker = user;
        ent.Comp.ListensUntil = _timing.CurTime + ent.Comp.ListenTime;
        EnsureComp<ActiveListenerComponent>(ent).Range = ent.Comp.ListenRange;
        _audio.PlayPvs(ent.Comp.KnockSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-road-knock-self"), ent, user);
        if (OwnerOf(ent) is { } owner)
            _popup.PopupEntity(Loc.GetString("wg-diona-road-knocked", ("tree", TreeName(ent))), owner, owner, PopupType.Medium);
    }

    /// <summary>
    /// Passes what the one who knocked says by the tree, and nobody else, to its owner alone, as text and not as speech, so nothing near the owner can
    /// repeat it.
    /// </summary>
    private void OnListen(Entity<WGRoadTreeComponent> ent, ref ListenEvent args)
    {
        if (_timing.CurTime >= ent.Comp.ListensUntil || args.Source != ent.Comp.Knocker || OwnerOf(ent) is not { } owner || owner == args.Source
            || !TryComp<ActorComponent>(owner, out var actor))
            return;

        var heard = args.Language is { } language && !_language.CanUnderstand(owner, language.ID)
            ? Loc.GetString("wg-diona-road-heard-unknown")
            : args.Message;
        var text = Loc.GetString("wg-diona-road-heard", ("tree", TreeName(ent)), ("message", FormattedMessage.EscapeText(heard)));
        _chat.ChatMessageToOne(ChatChannel.Local, heard, text, EntityUid.Invalid, false, actor.PlayerSession.Channel);
    }

    private void OnExamined(Entity<WGRoadTreeComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (ent.Comp.GrowsInto != null)
        {
            var left = (int) Math.Ceiling(Math.Max(0, (ent.Comp.GrownAt - _timing.CurTime).TotalMinutes));
            args.PushMarkup(Loc.GetString("wg-diona-road-examine-cutting", ("minutes", left)));
            return;
        }

        args.PushMarkup(Loc.GetString(IsOwn(args.Examiner, ent.Comp) ? "wg-diona-road-examine-own" : "wg-diona-road-examine-tree"));
    }

    #endregion
}
