using System.Linq;
using System.Numerics;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.PlayerAsk;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Popups;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.PlayerAsk;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.ShipRepair;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Localizations;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// The ship takes root: a Diona plants a heart root in a ship whose owner agrees, and leads its wood along under the floors.
/// The wood grows floors and walls back where there were some, and freshens the air in the light, for as long as it has
/// water and light itself. See WGHeartRootSystem.Harm for what hurts it and how it ends.
/// </summary>
public sealed partial class WGHeartRootSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;
    [Dependency] private WGHullSectionSystem _hull = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGShipAccessSystem _access = default!;

    private static readonly ProtoId<AlertPrototype> AskAlert = "WGHeartRootAsk";
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly Vector2i[] Neighbours = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
    private static readonly string[] Poisons = ["WeedKiller", "PlantBGone"];

    /// <summary>Seconds from one look at a heart and its tiles to the next.</summary>
    private const float Step = 5f;

    /// <summary>How long after a hit a tile without wood still counts, in seconds.</summary>
    private const float BlastWait = 10f;

    /// <summary>In how many looks every tile has had its light, air and walls seen to: one minute.</summary>
    private const int Turns = 12;

    /// <summary>How long wood takes to wither once nothing feeds it.</summary>
    private const float WitherTime = 300f;

    private TimeSpan _nextWither;

    /// <summary>Set while a tile is changed by the wood itself, which is no wound.</summary>
    private bool _growing;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHeartPlanterComponent, GetVerbsEvent<Verb>>(OnPlanterVerbs);
        SubscribeLocalEvent<WGHeartPlanterComponent, WGPlantHeartDoAfterEvent>(OnPlanted);
        SubscribeLocalEvent<WGHeartAskerComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGHeartRootComponent, ExaminedEvent>(OnExamined);
        InitializeHarm();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var hearts = EntityQueryEnumerator<WGHeartRootComponent>();
        while (hearts.MoveNext(out var uid, out var heart))
        {
            if (now < heart.NextStep)
                continue;

            heart.NextStep = now + TimeSpan.FromSeconds(Step);
            Live((uid, heart));
        }

        if (now < _nextWither)
            return;

        _nextWither = now + TimeSpan.FromSeconds(Step);
        Wither();
    }

    #region Planting

    private void OnPlanterVerbs(Entity<WGHeartPlanterComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner || !args.CanInteract)
            return;

        if (HeartOf(ent) is not { } heart)
        {
            if (Transform(ent).GridUid is { } grid && HasComp<ShuttleDeedComponent>(grid))
            {
                args.Verbs.Add(new Verb
                {
                    Text = Loc.GetString("wg-diona-heart-verb-plant"),
                    Message = Loc.GetString("wg-diona-heart-verb-plant-message"),
                    Act = () => TryPlant(ent),
                });
            }

            return;
        }

        if (Transform(ent).GridUid is { } here && here == Transform(heart).GridUid)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("wg-diona-heart-verb-lead"),
                Message = Loc.GetString("wg-diona-heart-verb-lead-message"),
                Act = () => TryLead(ent),
            });
        }

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-diona-heart-verb-wither"),
            Message = Loc.GetString("wg-diona-heart-verb-wither-message"),
            Act = () => QueueDel(heart),
        });
    }

    /// <summary>The heart root of whoever is in this body, on any ship and asleep or not.</summary>
    private Entity<WGHeartRootComponent>? HeartOf(EntityUid diona)
    {
        var player = CompOrNull<ActorComponent>(diona)?.PlayerSession.UserId;
        var query = AllEntityQuery<WGHeartRootComponent>();
        while (query.MoveNext(out var uid, out var heart))
        {
            if (!TerminatingOrDeleted(uid) && (heart.Player != null ? heart.Player == player : heart.Planter == diona))
                return (uid, heart);
        }

        return null;
    }

    /// <summary>Starts planting on the owner's own ship, or asks an owner aboard, or tells the Diona why it can't.</summary>
    public bool TryPlant(Entity<WGHeartPlanterComponent> ent)
    {
        if (!_body.CanAct(ent) || !Allow(ent, WhyNotPlant(ent, out var ship, out _)))
            return false;

        if (_access.IsOwner(ent, ship))
            return StartPlanting(ent);

        if (OwnerAboard(ship) is not { } owner)
            return Allow(ent, "wg-diona-heart-refuse-owner");

        if (!_ask.TryAsk(ent, owner, AskAlert, ent.Comp.AskTime))
            return Allow(ent, "wg-diona-heart-refuse-asked");

        EnsureComp<WGHeartAskerComponent>(ent).Ship = ship;
        _popup.PopupEntity(Loc.GetString("wg-diona-heart-ask", ("user", Identity.Entity(ent, EntityManager))), owner, owner, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-diona-heart-ask-self"), ent, ent);
        return true;
    }

    /// <summary>A player on a ship who owns it, to be asked about it.</summary>
    public EntityUid? OwnerAboard(EntityUid ship)
    {
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } owner && Transform(owner).GridUid == ship && _access.IsOwner(owner, ship))
                return owner;
        }

        return null;
    }

    private void OnAccepted(Entity<WGHeartAskerComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != AskAlert)
            return;

        var ship = ent.Comp.Ship;
        RemCompDeferred<WGHeartAskerComponent>(ent);
        // The answer is for the ship it was asked on, from someone who owns it now.
        if (TryComp<WGHeartPlanterComponent>(ent, out var planter) && Transform(ent).GridUid == ship && _access.IsOwner(args.Asked, ship)
            && _body.CanAct(ent) && Allow(ent, WhyNotPlant(ent, out _, out _)))
            StartPlanting((ent, planter));
    }

    private bool StartPlanting(Entity<WGHeartPlanterComponent> ent)
    {
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.PlantTime, new WGPlantHeartDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    private bool Allow(EntityUid uid, string? refusal)
    {
        if (refusal == null)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), uid, uid);
        return false;
    }

    private string? WhyNotPlant(EntityUid diona, out Entity<MapGridComponent> ship, out Vector2i tile)
    {
        ship = default;
        tile = default;
        var xform = Transform(diona);
        if (xform.GridUid is not { } grid || !HasComp<ShuttleDeedComponent>(grid) || !TryComp<MapGridComponent>(grid, out var comp))
            return "wg-diona-heart-refuse-ship";

        if (HeartOf(diona) != null)
            return "wg-diona-heart-refuse-one";

        ship = (grid, comp);
        tile = _map.TileIndicesFor(grid, comp, xform.Coordinates);
        return !IsOpen(ship, tile) && HeartAt(grid, tile) == null && !IsBlocked(ship, tile, false) ? null : "wg-diona-heart-refuse-spot";
    }

    private void OnPlanted(Entity<WGHeartPlanterComponent> ent, ref WGPlantHeartDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!_body.CanAct(ent) || !Allow(ent, WhyNotPlant(ent, out var ship, out var tile)))
            return;

        var heart = SpawnAttachedTo(ent.Comp.Heart, _map.GridTileToLocal(ship, ship.Comp, tile));
        var comp = Comp<WGHeartRootComponent>(heart);
        comp.Player = CompOrNull<ActorComponent>(ent)?.PlayerSession.UserId;
        comp.Planter = ent;
        Cover((heart, comp), ship, tile);
        _popup.PopupEntity(Loc.GetString("wg-diona-heart-planted"), ent, ent);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):player} planted {ToPrettyString(heart):entity} on {ToPrettyString(ship.Owner):grid}");
    }

    /// <summary>Has a Diona's heart root grow toward where it stands, also where it was cut back before.</summary>
    public bool TryLead(EntityUid diona)
    {
        if (HeartOf(diona) is not { } heart || Transform(diona).GridUid is not { } grid || Transform(heart).GridUid != grid
            || !TryComp<MapGridComponent>(grid, out var comp) || !_body.CanAct(diona))
            return false;

        var goal = _map.TileIndicesFor(grid, comp, Transform(diona).Coordinates);
        heart.Comp.Goal = goal;
        heart.Comp.KeptOut.RemoveWhere(tile => (tile - goal).LengthSquared <= 4);
        _popup.PopupEntity(Loc.GetString("wg-diona-heart-led"), diona, diona);
        return true;
    }

    private void OnExamined(Entity<WGHeartRootComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var water = _solutions.TryGetSolution(ent.Owner, ent.Comp.Tank, out _, out var tank) ? tank.GetTotalPrototypeQuantity("Water").Int() : 0;
        args.PushMarkup(Loc.GetString("wg-diona-heart-examine", ("tiles", ent.Comp.Tiles.Count), ("max", ent.Comp.MaxTiles), ("water", water),
            ("light", (int) (LitShare(ent.Comp) * 100f))));
        if (!ent.Comp.Thrives)
            args.PushMarkup(Loc.GetString(ent.Comp.Dry < ent.Comp.DryTime ? "wg-diona-heart-examine-still" : "wg-diona-heart-examine-dying"));
    }

    #endregion

    #region Living

    private static float LitShare(WGHeartRootComponent heart)
    {
        return heart.Tiles.Count == 0 ? 0f : heart.Tiles.Values.Count(tile => tile.Lit) / (float) heart.Tiles.Count;
    }

    /// <summary>One look at a heart: what it drinks, what each of its tiles needs, and where it goes next.</summary>
    private void Live(Entity<WGHeartRootComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } uid || !xform.Anchored || !TryComp<MapGridComponent>(uid, out var comp))
            return;

        Entity<MapGridComponent> ship = (uid, comp);
        EnsureComp<WGRootedShipComponent>(ship).Hearts.Add(ent);

        // A piece that broke off is nobody's ship until it is put back.
        ent.Comp.Thrives = Drink(ent) & HasComp<ShuttleDeedComponent>(ship) & LitShare(ent.Comp) >= ent.Comp.LightShare - 0.0001f;
        var index = 0;
        foreach (var (tile, root) in ent.Comp.Tiles.ToArray())
        {
            Tend(ent, ship, tile, root, index++ % Turns == ent.Comp.Turn);
        }

        ent.Comp.Turn = (ent.Comp.Turn + 1) % Turns;
        if (ent.Comp.Tiles.Count == 0)
        {
            QueueDel(ent);
            return;
        }

        if (!ent.Comp.Thrives)
        {
            ent.Comp.Dry += Step;
            if (ent.Comp.Dry >= ent.Comp.DryTime)
                GoBack(ent, ship);
            return;
        }

        ent.Comp.Dry = 0f;
        ent.Comp.DieBack = 0f;
        ent.Comp.Spread = Math.Min(ent.Comp.Spread + Step, ent.Comp.SpreadTime);
        if (ent.Comp.Spread < ent.Comp.SpreadTime || ent.Comp.Tiles.Count >= ent.Comp.MaxTiles || FindNext(ent, ship) is not { } next)
            return;

        ent.Comp.Spread = 0f;
        Cover(ent, ship, next);
    }

    /// <summary>Takes the water of one step out of the tank. Weed killer in it hurts, and anything else drains away.</summary>
    private bool Drink(Entity<WGHeartRootComponent> ent)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Tank, out var tank, out var solution))
            return false;

        foreach (var poison in Poisons)
        {
            var amount = solution.GetTotalPrototypeQuantity(poison);
            if (amount <= FixedPoint2.Zero)
                continue;

            _solutions.RemoveReagent(tank.Value, poison, amount);
            Hurt(ent, amount.Float() * 5f);
        }

        _solutions.SplitSolutionWithout(tank.Value, FixedPoint2.New(1), "Water");
        var sip = FixedPoint2.New(ent.Comp.Water * Step / 600f);
        return solution.GetTotalPrototypeQuantity("Water") >= sip && _solutions.RemoveReagent(tank.Value, "Water", sip);
    }

    /// <summary>Looks after one tile: whether its wood is still there, whether it burns, and what it can grow back.</summary>
    private void Tend(Entity<WGHeartRootComponent> ent, Entity<MapGridComponent> ship, Vector2i tile, WGRootTile root, bool full)
    {
        var open = IsOpen(ship, tile);
        EntityUid? mat = null, wall = null, rootWall = null;
        var anchored = _map.GetAnchoredEntities(ship, ship.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (TerminatingOrDeleted(uid.Value) || EntityManager.IsQueuedForDeletion(uid.Value))
                continue;

            if (HasComp<WGRootMatComponent>(uid))
                mat = uid;
            else if (HasComp<WGRootWallComponent>(uid))
                rootWall = uid;
            else if (_tags.HasTag(uid.Value, WallTag))
                wall = uid;
        }

        if (!open && mat == null)
        {
            // A blast takes the wood first and may take the floor a few ticks later.
            if (root.Quiet > Math.Max(0f, ent.Comp.HitWait - BlastWait))
            {
                root.Quiet -= Step;
                return;
            }

            // Burned off, cut or poisoned, and not blown away with its floor.
            Uncover(ent, ship, tile, WitherTime);
            return;
        }

        if (wall != null && rootWall != null)
        {
            QueueDel(rootWall);
            rootWall = null;
        }

        SpreadFire(ship, tile, mat, rootWall);
        root.Quiet = Math.Max(0f, root.Quiet - Step);
        if (full)
        {
            root.Lit = mat is { } lit && _body.InBrightLight(lit);
            if (root.Lit && ent.Comp.Thrives)
                Freshen(ship, tile, ent.Comp.Air);
            if (wall is { } stands)
                Hold(root, stands, tile);
        }

        if (!ent.Comp.Thrives || root.Quiet > 0f)
            return;

        if (open)
        {
            root.Work += Step;
            if (root.Work < ent.Comp.FloorTime || _hull.IsOccupied(ship, tile, null) || _hull.IsReserved(ship, tile) || _hull.WouldSplitOff(ship, tile))
                return;

            root.Work = 0f;
            _growing = true;
            _map.SetTile(ship, ship.Comp, tile, new Tile(_tiles[ent.Comp.Floor.Id].TileId));
            _growing = false;
            if (mat == null)
                SpawnAttachedTo(ent.Comp.Mat, _map.GridTileToLocal(ship, ship.Comp, tile));
            return;
        }

        if (!root.Wall || wall != null || rootWall != null)
        {
            root.Work = 0f;
            return;
        }

        root.Work += Step;
        if (root.Work < ent.Comp.WallTime || IsBlocked(ship, tile, true))
            return;

        root.Work = 0f;
        Hold(root, SpawnAttachedTo(ent.Comp.Wall, _map.GridTileToLocal(ship, ship.Comp, tile)), tile);
    }

    /// <summary>A wall over the wood is remembered, and tells when it is hurt.</summary>
    private void Hold(WGRootTile root, EntityUid wall, Vector2i tile)
    {
        root.Wall = true;
        EnsureComp<WGRootHeldWallComponent>(wall).Tile = tile;
    }

    /// <summary>Turns stale breath into air, one for one: nothing is made from nothing.</summary>
    private void Freshen(Entity<MapGridComponent> ship, Vector2i tile, float moles)
    {
        if (_atmos.GetTileMixture(ship.Owner, Transform(ship).MapUid, tile, true) is not { Immutable: false } air)
            return;

        var amount = Math.Min(moles, air.GetMoles(Gas.CarbonDioxide));
        if (amount <= 0f)
            return;

        air.AdjustMoles(Gas.CarbonDioxide, -amount);
        air.AdjustMoles(Gas.Oxygen, amount);
    }

    /// <summary>The free tile beside its wood that is nearest to where it was led, or to the heart.</summary>
    private Vector2i? FindNext(Entity<WGHeartRootComponent> ent, Entity<MapGridComponent> ship)
    {
        var goal = ent.Comp.Goal ?? _map.TileIndicesFor(ship, ship.Comp, Transform(ent).Coordinates);
        var best = new List<Vector2i>();
        var nearest = float.MaxValue;
        var seen = new HashSet<Vector2i>();
        foreach (var from in ent.Comp.Tiles.Keys)
        {
            foreach (var way in Neighbours)
            {
                var tile = from + way;
                if (!seen.Add(tile) || ent.Comp.KeptOut.Contains(tile) || IsOpen(ship, tile) || HeartAt(ship, tile) != null)
                    continue;

                var distance = (tile - goal).LengthSquared;
                if (distance > nearest)
                    continue;

                if (distance < nearest)
                    best.Clear();
                nearest = distance;
                best.Add(tile);
            }
        }

        return best.Count == 0 ? null : _random.Pick(best);
    }

    private void Cover(Entity<WGHeartRootComponent> ent, Entity<MapGridComponent> ship, Vector2i tile)
    {
        var rooted = EnsureComp<WGRootedShipComponent>(ship);
        rooted.Hearts.Add(ent);
        // Wood that was dying here lives on.
        rooted.Withering.Remove(tile);
        var root = new WGRootTile();
        ent.Comp.Tiles[tile] = root;
        EntityUid? mat = null;
        var walls = new List<EntityUid>();
        var anchored = _map.GetAnchoredEntities(ship, ship.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<WGRootMatComponent>(uid) && !EntityManager.IsQueuedForDeletion(uid.Value))
                mat = uid;
            else if (_tags.HasTag(uid.Value, WallTag))
                walls.Add(uid.Value);
        }

        mat ??= SpawnAttachedTo(ent.Comp.Mat, _map.GridTileToLocal(ship, ship.Comp, tile));
        root.Lit = _body.InBrightLight(mat.Value);
        foreach (var wall in walls)
        {
            Hold(root, wall, tile);
        }
    }

    #endregion

    #region The ship around it

    /// <summary>Whether a tile is a hole or bare lattice, open to space.</summary>
    private bool IsOpen(Entity<MapGridComponent> ship, Vector2i tile)
    {
        var at = _map.GetTileRef(ship, tile).Tile;
        return at.IsEmpty || ((ContentTileDefinition) _tiles[at.TypeId]).MapAtmosphere;
    }

    /// <summary>Whether something solid, or anyone if they count, is on a tile. What is left of a wall is grown over.</summary>
    private bool IsBlocked(Entity<MapGridComponent> ship, Vector2i tile, bool bodies)
    {
        var anchored = _map.GetAnchoredEntities(ship, ship.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (MetaData(uid.Value).EntityPrototype?.ID != "Girder" && TryComp<PhysicsComponent>(uid, out var body) && body.CanCollide && body.Hard)
                return true;
        }

        if (!bodies)
            return false;

        var here = new HashSet<Entity<MobStateComponent>>();
        _lookup.GetLocalEntitiesIntersecting(ship, Box2.CenteredAround(_map.TileCenterToVector(ship, tile), new Vector2(0.9f, 0.9f)), here);
        return here.Count > 0;
    }

    /// <summary>The heart whose wood runs under a tile.</summary>
    private Entity<WGHeartRootComponent>? HeartAt(EntityUid ship, Vector2i tile)
    {
        if (!TryComp<WGRootedShipComponent>(ship, out var rooted))
            return null;

        foreach (var uid in rooted.Hearts)
        {
            if (!TerminatingOrDeleted(uid) && Transform(uid).GridUid == ship && TryComp<WGHeartRootComponent>(uid, out var heart) && heart.Tiles.ContainsKey(tile))
                return (uid, heart);
        }

        return null;
    }

    #endregion
}
