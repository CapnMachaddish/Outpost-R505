using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.PlayerAsk;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Atmos.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Become the room: a Diona stands still and lets its vines run over the floor, the tables and the walls around it. Its hands
/// reach whatever they touch (<see cref="WGRoomReachSystem"/>), and it feels every step on them. All its vines have one timer.
/// </summary>
public sealed partial class WGRoomSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WGHeartRootSystem _ships = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGRoomReachSystem _reach = default!;
    [Dependency] private WGShipAccessSystem _access = default!;

    private static readonly ProtoId<AlertPrototype> AskAlert = "WGRoomAsk";
    private static readonly Vector2i[] Neighbours = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    /// <summary>How far its body may shift before the vines tear.</summary>
    private const float Slack = 0.4f;

    /// <summary>The chance, each step, that a burning vine lights the one beside it.</summary>
    private const float FireChance = 0.6f;

    /// <summary>What weed killer that ran down the vines does to the body.</summary>
    private const float Poison = 10f;

    private static readonly TimeSpan FeelEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PatEvery = TimeSpan.FromSeconds(2);

    /// <summary>What was let go of over the vines this tick, to be seen sliding there once it lies somewhere.</summary>
    private readonly List<(EntityUid Diona, EntityUid Item)> _sliding = new();

    /// <summary>Set while its own vines hurt a body, which counts as no hit.</summary>
    private bool _own;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRoomMakerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGRoomMakerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGRoomMakerComponent, WGBecomeRoomActionEvent>(OnAction);
        SubscribeLocalEvent<WGRoomMakerComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGRoomMakerComponent, WGPullInVinesDoAfterEvent>(OnPulledIn);
        SubscribeLocalEvent<WGRoomMakerComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGRoomMakerComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGRoomComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGRoomComponent, DidUnequipHandEvent>(OnLetGo);
        SubscribeLocalEvent<WGRoomComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGRoomVineComponent, EntityTerminatingEvent>(OnVineGone);
        SubscribeLocalEvent<WGRoomVineComponent, StartCollideEvent>(OnStep);
        SubscribeLocalEvent<WGRoomVineComponent, ReactionEntityEvent>(OnSplashed);
    }

    private void OnMapInit(Entity<WGRoomMakerComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGRoomMakerComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent, ent.Comp.ActionEntity);
        Clear(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        Slide();
        var now = _timing.CurTime;
        var due = new List<Entity<WGRoomMakerComponent>>();
        var query = EntityQueryEnumerator<WGRoomComponent, WGRoomMakerComponent>();
        while (query.MoveNext(out var uid, out _, out var maker))
        {
            if (now < maker.NextStep)
                continue;

            maker.NextStep = now + maker.Interval;
            due.Add((uid, maker));
        }

        foreach (var diona in due)
        {
            Live(diona);
        }
    }

    #region Letting go

    private void OnAction(Entity<WGRoomMakerComponent> ent, ref WGBecomeRoomActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (HasComp<WGRoomComponent>(ent))
            StartPullIn(ent);
        else
            TrySpread(ent);
    }

    /// <summary>Starts spreading, asks the ship's owner first, or tells the Diona why it can't.</summary>
    public bool TrySpread(Entity<WGRoomMakerComponent> ent)
    {
        if (!_body.CanAct(ent) || !Allow(ent, WhyNot(ent)))
            return false;

        if (Transform(ent).GridUid is not { } grid || !HasComp<ShuttleDeedComponent>(grid) || _access.IsOwner(ent, grid))
        {
            Spread(ent);
            return true;
        }

        if (_ships.OwnerAboard(grid) is not { } owner)
            return Allow(ent, "wg-diona-room-refuse-owner");

        if (!_ask.TryAsk(ent, owner, AskAlert, ent.Comp.AskTime))
            return Allow(ent, "wg-diona-room-refuse-asked");

        ent.Comp.Asked = owner;
        _popup.PopupEntity(Loc.GetString("wg-diona-room-ask", ("user", Identity.Entity(ent, EntityManager))), owner, owner, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-diona-room-ask-self"), ent, ent);
        return true;
    }

    private void OnAccepted(Entity<WGRoomMakerComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != AskAlert || args.Asked != ent.Comp.Asked)
            return;

        ent.Comp.Asked = null;
        if (Transform(ent).GridUid is { } grid && _access.IsOwner(args.Asked, grid) && !HasComp<WGRoomComponent>(ent)
            && _body.CanAct(ent) && Allow(ent, WhyNot(ent)))
            Spread(ent);
    }

    private bool Allow(EntityUid uid, string? refusal)
    {
        if (refusal == null)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), uid, uid);
        return false;
    }

    private string? WhyNot(Entity<WGRoomMakerComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || xform.ParentUid != grid || !HasComp<MapGridComponent>(grid) || _containers.IsEntityInContainer(ent)
            || HasComp<WGRootedComponent>(ent) || TryComp<BuckleComponent>(ent, out var buckle) && buckle.Buckled)
            return "wg-diona-room-refuse-stand";

        if (ent.Comp.LastHurt != TimeSpan.MinValue && _timing.CurTime < ent.Comp.LastHurt + ent.Comp.HurtWait)
            return "wg-diona-room-refuse-hurt";

        return !TryComp<BloodstreamComponent>(ent, out var blood) || _bloodstream.GetBloodLevelPercentage(ent, blood) < ent.Comp.SapFloor
            ? "wg-diona-room-refuse-sap"
            : null;
    }

    private void Spread(Entity<WGRoomMakerComponent> ent)
    {
        var xform = Transform(ent);
        var grid = xform.GridUid!.Value;
        ent.Comp.Where = xform.Coordinates;
        ent.Comp.Middle = _map.TileIndicesFor(grid, Comp<MapGridComponent>(grid), xform.Coordinates);
        ent.Comp.Grown = 0;
        ent.Comp.Hits = 0;
        ent.Comp.Poisoned.Clear();
        var room = EnsureComp<WGRoomComponent>(ent);
        room.Grid = grid;
        Dirty(ent, room);
        Lay(ent, (ent, room), ent.Comp.Middle);
        _popup.PopupEntity(Loc.GetString("wg-diona-room-spread", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} let its vines run over {ToPrettyString(grid):grid}");
    }

    private void Lay(Entity<WGRoomMakerComponent> ent, Entity<WGRoomComponent> room, Vector2i tile)
    {
        var vine = SpawnAttachedTo(ent.Comp.Vine, _map.GridTileToLocal(room.Comp.Grid, Comp<MapGridComponent>(room.Comp.Grid), tile));
        var comp = Comp<WGRoomVineComponent>(vine);
        comp.Diona = ent;
        comp.Tile = tile;
        ent.Comp.Vines[tile] = vine;
        ent.Comp.Grown++;
        room.Comp.Tiles.Add(tile);
        Dirty(room);
        _body.SpendSap(ent, ent.Comp.SapPerVine);
        if (ent.Comp.Grown % 5 == 1)
            _audio.PlayPvs(ent.Comp.Rustle, vine);
    }

    /// <summary>The free tile nearest to it that the vines can run to: over floor, tables and onto a wall, but not through one.</summary>
    private Vector2i? FindNext(Entity<WGRoomMakerComponent> ent, Entity<WGRoomComponent> room)
    {
        var grid = Comp<MapGridComponent>(room.Comp.Grid);
        var eye = _transform.GetMapCoordinates(ent);
        var best = new List<Vector2i>();
        var nearest = float.MaxValue;
        var seen = new HashSet<Vector2i>();
        foreach (var from in ent.Comp.Vines.Keys)
        {
            if (from != ent.Comp.Middle && FillsTile(room.Comp.Grid, grid, from).Count > 0)
                continue;

            foreach (var way in Neighbours)
            {
                var tile = from + way;
                var distance = (tile - ent.Comp.Middle).LengthSquared;
                if (seen.Contains(tile) || ent.Comp.Vines.ContainsKey(tile) || distance > ent.Comp.Radius * ent.Comp.Radius || distance > nearest
                    || IsHole(room.Comp.Grid, grid, tile)
                    || !_examine.InRangeUnOccluded(eye, _transform.ToMapCoordinates(_map.GridTileToLocal(room.Comp.Grid, grid, tile)), ent.Comp.Radius + 1f, null)
                    || !CanRun(room.Comp.Grid, grid, from, tile))
                    continue;

                seen.Add(tile);
                if (distance < nearest)
                    best.Clear();
                nearest = distance;
                best.Add(tile);
            }
        }

        return best.Count == 0 ? null : _random.Pick(best);
    }

    private bool IsHole(EntityUid uid, MapGridComponent grid, Vector2i tile)
    {
        var at = _map.GetTileRef(uid, grid, tile).Tile;
        return at.IsEmpty || ((ContentTileDefinition) _tiles[at.TypeId]).MapAtmosphere;
    }

    /// <summary>What bars the way on a tile and fills it: a wall, a closed door, a whole window. Vines climb it, and go no further.</summary>
    private HashSet<EntityUid> FillsTile(EntityUid uid, MapGridComponent grid, Vector2i tile)
    {
        var fills = new HashSet<EntityUid>();
        var middle = _map.TileCenterToVector(uid, grid, tile);
        var anchored = _map.GetAnchoredEntities(uid, grid, tile);
        while (anchored.MoveNext(out var other))
        {
            if (!TryComp<PhysicsComponent>(other, out var body) || !body.CanCollide || !body.Hard || (body.CollisionLayer & (int) WGRoomReachSystem.Barrier) == 0
                || !TryComp<FixturesComponent>(other, out var fixtures))
                continue;

            var xform = Transform(other.Value);
            var at = new Transform(xform.LocalPosition, xform.LocalRotation);
            // One that only stands along an edge or a corner leaves the middle free.
            if (fixtures.Fixtures.Values.Any(fixture => fixture.Hard && _fixtures.TestPoint(fixture.Shape, at, middle)))
                fills.Add(other.Value);
        }

        return fills;
    }

    /// <summary>Whether nothing stands between two tiles that share an edge, such as a windoor or a window along it.</summary>
    private bool CanRun(EntityUid uid, MapGridComponent grid, Vector2i from, Vector2i to)
    {
        var fills = FillsTile(uid, grid, to);
        return _interaction.InRangeUnobstructed(
            _transform.ToMapCoordinates(_map.GridTileToLocal(uid, grid, from)),
            _transform.ToMapCoordinates(_map.GridTileToLocal(uid, grid, to)),
            2f, WGRoomReachSystem.Barrier, other => fills.Contains(other) || !Transform(other).Anchored);
    }

    #endregion

    #region Being it

    /// <summary>One look at a room: whether its Diona still stands there, what the fire and the weed killer reach, and one more tile.</summary>
    private void Live(Entity<WGRoomMakerComponent> ent)
    {
        if (!TryComp<WGRoomComponent>(ent, out var room))
            return;

        var xform = Transform(ent);
        if (!_body.IsFree(ent) || TerminatingOrDeleted(room.Grid) || xform.ParentUid != ent.Comp.Where.EntityId
            || !_transform.InRange(xform.Coordinates, ent.Comp.Where, Slack))
        {
            Wither(ent);
            return;
        }

        RunDown(ent);
        // The last of it may have cost the Diona its feet.
        if (!TryComp(ent, out room) || ent.Comp.Grown >= ent.Comp.MaxVines || _bloodstream.GetBloodLevelPercentage(ent) < ent.Comp.SapFloor / 2f
            || FindNext(ent, (ent, room)) is not { } next)
            return;

        Lay(ent, (ent, room), next);
    }

    /// <summary>Fire and weed killer run along the vines, a tile a step, down to the body they grow from.</summary>
    private void RunDown(Entity<WGRoomMakerComponent> ent)
    {
        var burning = ent.Comp.Vines.Where(vine => IsBurning(vine.Value)).Select(vine => vine.Key).ToList();
        foreach (var tile in burning)
        {
            if (tile == ent.Comp.Middle && !IsBurning(ent))
                _flammable.AdjustFireStacks(ent, 1f, ignite: true);

            foreach (var way in Neighbours)
            {
                if (ent.Comp.Vines.TryGetValue(tile + way, out var vine) && !IsBurning(vine) && _random.Prob(FireChance))
                    _flammable.AdjustFireStacks(vine, 1f, ignite: true);
            }
        }

        var poisoned = ent.Comp.Poisoned.ToList();
        ent.Comp.Poisoned.Clear();
        foreach (var tile in poisoned)
        {
            foreach (var way in Neighbours)
            {
                if (ent.Comp.Vines.ContainsKey(tile + way) && !poisoned.Contains(tile + way))
                    ent.Comp.Poisoned.Add(tile + way);
            }

            if (ent.Comp.Vines.TryGetValue(tile, out var vine))
                Del(vine);
            if (tile == ent.Comp.Middle)
                Hurt(ent, "Poison", Poison);
        }
    }

    private bool IsBurning(EntityUid uid)
    {
        return TryComp<FlammableComponent>(uid, out var fire) && fire.OnFire;
    }

    private void Hurt(EntityUid uid, string type, float amount)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict[type] = FixedPoint2.New(amount);
        _own = true;
        _damageable.TryChangeDamage(uid, damage, ignoreResistances: true);
        _own = false;
    }

    private void OnSplashed(Entity<WGRoomVineComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method == ReactionMethod.Touch && TryComp<WGRoomMakerComponent>(ent.Comp.Diona, out var maker) && maker.WeedKillers.Contains(args.Reagent.ID))
            maker.Poisoned.Add(ent.Comp.Tile);
    }

    /// <summary>A vine cut or burned hurts, and the sap in it is spent.</summary>
    private void OnVineGone(Entity<WGRoomVineComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TerminatingOrDeleted(ent.Comp.Diona) || !TryComp<WGRoomMakerComponent>(ent.Comp.Diona, out var maker)
            || !maker.Vines.TryGetValue(ent.Comp.Tile, out var vine) || vine != ent.Owner)
            return;

        maker.Vines.Remove(ent.Comp.Tile);
        if (TryComp<WGRoomComponent>(ent.Comp.Diona, out var room))
        {
            room.Tiles.Remove(ent.Comp.Tile);
            Dirty(ent.Comp.Diona, room);
        }

        Hurt(ent.Comp.Diona, "Slash", 1f);
    }

    private void OnStep(Entity<WGRoomVineComponent> ent, ref StartCollideEvent args)
    {
        if (args.OtherEntity == ent.Comp.Diona || !HasComp<MobStateComponent>(args.OtherEntity)
            || !TryComp<WGRoomMakerComponent>(ent.Comp.Diona, out var maker) || _timing.CurTime < maker.NextFeel)
            return;

        maker.NextFeel = _timing.CurTime + FeelEvery;
        _popup.PopupCoordinates(Loc.GetString("wg-diona-room-step"), Transform(ent).Coordinates, ent.Comp.Diona);
    }

    private void OnGetVerbs(Entity<WGRoomComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (args.User != ent.Owner || !args.CanInteract || !HasComp<MobStateComponent>(args.Target) || !_reach.Touches(ent, args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-diona-room-verb-pat"),
            Act = () => Pat(ent, target),
        });
    }

    /// <summary>A vine reaches up and pats someone on the head.</summary>
    public bool Pat(Entity<WGRoomComponent> ent, EntityUid target)
    {
        if (!TryComp<WGRoomMakerComponent>(ent, out var maker) || _timing.CurTime < maker.NextPat || !_reach.Touches(ent, target))
            return false;

        maker.NextPat = _timing.CurTime + PatEvery;
        _audio.PlayPvs(maker.Rustle, target);
        _popup.PopupEntity(Loc.GetString("wg-diona-room-pat", ("target", Identity.Entity(target, EntityManager))), target);
        return true;
    }

    private void OnLetGo(Entity<WGRoomComponent> ent, ref DidUnequipHandEvent args)
    {
        _sliding.Add((ent, args.Unequipped));
    }

    /// <summary>What it set down across the room is seen sliding there along the vines.</summary>
    private void Slide()
    {
        foreach (var (diona, item) in _sliding)
        {
            if (TerminatingOrDeleted(diona) || TerminatingOrDeleted(item) || _containers.IsEntityInContainer(item)
                || _transform.InRange(Transform(diona).Coordinates, Transform(item).Coordinates, SharedInteractionSystem.InteractionRange))
                continue;

            _storage.PlayPickupAnimation(item, Transform(diona).Coordinates, Transform(item).Coordinates, Transform(item).LocalRotation);
        }

        _sliding.Clear();
    }

    private void OnExamined(Entity<WGRoomComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-diona-room-examine", ("user", Identity.Entity(ent, EntityManager))));
    }

    #endregion

    #region Being someone again

    private void OnDamaged(Entity<WGRoomMakerComponent> ent, ref DamageChangedEvent args)
    {
        if (_own || args.DamageDelta is not { } delta || DamageSpecifier.GetPositive(delta).GetTotal() < 1)
            return;

        // One blow can be told about more than once, a part at a time.
        var fresh = ent.Comp.LastHurt != _timing.CurTime;
        ent.Comp.LastHurt = _timing.CurTime;
        if (fresh && HasComp<WGRoomComponent>(ent) && ++ent.Comp.Hits >= ent.Comp.MaxHits)
            Wither(ent);
    }

    private void OnRejuvenate(Entity<WGRoomMakerComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.LastHurt = TimeSpan.MinValue;
        ent.Comp.Hits = 0;
    }

    private void StartPullIn(Entity<WGRoomMakerComponent> ent)
    {
        if (_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.PullInTime, new WGPullInVinesDoAfterEvent(), ent)
            {
                MultiplyDelay = false,
                CancelDuplicate = false,
            }))
            _popup.PopupEntity(Loc.GetString("wg-diona-room-pull-in"), ent, ent);
    }

    private void OnPulledIn(Entity<WGRoomMakerComponent> ent, ref WGPullInVinesDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !HasComp<WGRoomComponent>(ent))
            return;

        args.Handled = true;
        PullIn(ent);
    }

    /// <summary>Takes every vine back in, with the sap in it.</summary>
    public void PullIn(Entity<WGRoomMakerComponent> ent)
    {
        _bloodstream.TryModifyBloodLevel(ent, ent.Comp.SapPerVine * ent.Comp.Vines.Count);
        Clear(ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-room-in", ("user", Identity.Entity(ent, EntityManager))), ent);
    }

    /// <summary>All of it dies at once, and the sap is lost.</summary>
    private void Wither(Entity<WGRoomMakerComponent> ent)
    {
        Clear(ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-room-withered"), ent, PopupType.MediumCaution);
    }

    private void Clear(Entity<WGRoomMakerComponent> ent)
    {
        // Forgotten first, so that none of them hurts to lose.
        var vines = ent.Comp.Vines.Values.ToList();
        ent.Comp.Vines.Clear();
        ent.Comp.Poisoned.Clear();
        foreach (var vine in vines)
        {
            QueueDel(vine);
        }

        if (!TerminatingOrDeleted(ent))
            RemComp<WGRoomComponent>(ent);
    }

    #endregion
}
