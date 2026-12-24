using System.Linq;
using Content.Server._WG.Shipyard;
using Content.Shared._Mono.ShipRepair;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Localizations;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Server.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// What hurts a heart root's wood, and how it ends: blows, fire, weed killer, a welder, hunger, the heart's death, a break in
/// the hull and a sale. Dead wood is counted on the grid, so it goes whether or not anything else is left of the heart.
/// </summary>
public sealed partial class WGHeartRootSystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedToolSystem _tools = default!;

    /// <summary>The most tiles a heart keeps out of.</summary>
    private const int MaxKeptOut = 200;

    /// <summary>How long a mat and a wall take to clear with a welder, and a mat to pull up by hand, in seconds.</summary>
    private const float ClearTime = 3f;
    private const float ClearWallTime = 8f;
    private const float CutTime = 2f;

    /// <summary>What a unit of weed killer does to wood, and what a step on fire does to a wall of it.</summary>
    private const float PoisonMat = 5f;
    private const float PoisonWall = 65f;
    private const float BurnWall = 220f;

    /// <summary>The chance, each step, that burning wood sets the wood beside it alight.</summary>
    private const float FireChance = 0.5f;

    private void InitializeHarm()
    {
        SubscribeLocalEvent<WGHeartRootComponent, EntityTerminatingEvent>(OnHeartGone);
        SubscribeLocalEvent<WGHeartRootComponent, InteractUsingEvent>(OnFeed);

        SubscribeLocalEvent<WGRootMatComponent, AnchorStateChangedEvent>(OnMatLoose);
        SubscribeLocalEvent<WGRootMatComponent, DamageChangedEvent>(OnMatDamaged);
        SubscribeLocalEvent<WGRootMatComponent, ReactionEntityEvent>(OnMatReaction);
        SubscribeLocalEvent<WGRootMatComponent, InteractUsingEvent>(OnMatUsing);
        SubscribeLocalEvent<WGRootMatComponent, WGClearRootDoAfterEvent>(OnMatCleared);
        SubscribeLocalEvent<WGRootMatComponent, GetVerbsEvent<InteractionVerb>>(OnMatVerbs);
        SubscribeLocalEvent<WGRootMatComponent, WGCutRootDoAfterEvent>(OnMatCut);

        SubscribeLocalEvent<WGRootWallComponent, ReactionEntityEvent>(OnWallReaction);
        SubscribeLocalEvent<WGRootWallComponent, InteractUsingEvent>(OnWallUsing);
        SubscribeLocalEvent<WGRootWallComponent, WGClearRootDoAfterEvent>(OnWallCleared);
        SubscribeLocalEvent<WGRootWallComponent, ShipRepairStoreQueryEvent>(OnRepairStore);

        SubscribeLocalEvent<WGRootHeldWallComponent, DamageChangedEvent>(OnHeldDamaged);
        SubscribeLocalEvent<WGRootHeldWallComponent, DestructionEventArgs>(OnHeldDestroyed);
        SubscribeLocalEvent<WGRootHeldWallComponent, EntityTerminatingEvent>(OnHeldGone);

        SubscribeLocalEvent<WGRootedShipComponent, TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<WGRootedShipComponent, GridSplitEvent>(OnSplit);
        SubscribeLocalEvent<ShipSoldEvent>(OnSold);
    }

    #region Wounds

    /// <summary>A tile of wood was hit: nothing heals there for a while, and what had healed is lost.</summary>
    private void Wound(EntityUid ship, Vector2i tile, bool tell)
    {
        if (HeartAt(ship, tile) is not { } heart || !heart.Comp.Tiles.TryGetValue(tile, out var root))
            return;

        root.Quiet = heart.Comp.HitWait;
        root.Work = 0f;
        if (tell)
            Tell(heart, ship, tile);
    }

    /// <summary>Its Diona feels where the wood is torn, if it is aboard, and not over and over in one fight.</summary>
    private void Tell(Entity<WGHeartRootComponent> heart, EntityUid ship, Vector2i tile)
    {
        var diona = heart.Comp.Player is { } player ? _players.TryGetSessionById(player, out var session) ? session.AttachedEntity : null : heart.Comp.Planter;
        if (_timing.CurTime < heart.Comp.NextAlarm || diona is not { } feels || !HasComp<WGHeartPlanterComponent>(feels) || Transform(feels).GridUid != ship
            || !TryComp<MapGridComponent>(ship, out var grid))
            return;

        heart.Comp.NextAlarm = _timing.CurTime + TimeSpan.FromSeconds(10);
        var way = _transform.ToMapCoordinates(_map.GridTileToLocal(ship, grid, tile)).Position - _transform.GetWorldPosition(feels);
        _popup.PopupEntity(Loc.GetString("wg-diona-heart-torn", ("tiles", (int) MathF.Round(way.Length())),
            ("direction", ContentLocalizationManager.FormatDirection(way.GetDir()).ToLowerInvariant())), feels, feels, PopupType.MediumCaution);
    }

    private void OnTileChanged(Entity<WGRootedShipComponent> ent, ref TileChangedEvent args)
    {
        if (_growing)
            return;

        foreach (var change in args.Changes)
        {
            if (change.NewTile.IsEmpty || ((ContentTileDefinition) _tiles[change.NewTile.TypeId]).MapAtmosphere)
                Wound(ent, change.GridIndices, true);
        }
    }

    private bool TryGetSpot(EntityUid uid, out Entity<MapGridComponent> ship, out Vector2i tile)
    {
        ship = default;
        tile = default;
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || TerminatingOrDeleted(grid) || !TryComp<MapGridComponent>(grid, out var comp))
            return false;

        ship = (grid, comp);
        tile = _map.TileIndicesFor(grid, comp, xform.Coordinates);
        return true;
    }

    private void OnMatDamaged(Entity<WGRootMatComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && TryGetSpot(ent, out var ship, out var tile))
            Wound(ship, tile, false);
    }

    /// <summary>Wood whose floor is gone doesn't drift about. The tile is remembered without it.</summary>
    private void OnMatLoose(Entity<WGRootMatComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored && !args.Detaching && !args.Reanchoring && !TerminatingOrDeleted(ent))
            QueueDel(ent);
    }

    private void OnHeldDamaged(Entity<WGRootHeldWallComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && Transform(ent).GridUid is { } ship)
            Wound(ship, ent.Comp.Tile, false);
    }

    private void OnHeldDestroyed(Entity<WGRootHeldWallComponent> ent, ref DestructionEventArgs args)
    {
        if (Transform(ent).GridUid is { } ship)
            Wound(ship, ent.Comp.Tile, true);
    }

    /// <summary>A wall that went without being hit was taken down on purpose, and isn't grown back.</summary>
    private void OnHeldGone(Entity<WGRootHeldWallComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TryGetSpot(ent, out var ship, out _) && HeartAt(ship, ent.Comp.Tile) is { } heart && heart.Comp.Tiles.TryGetValue(ent.Comp.Tile, out var root)
            && root.Quiet <= 0f && !IsOpen(ship, ent.Comp.Tile) && !HasComp<WGRootWallComponent>(ent))
            root.Wall = false;
    }

    private void Hurt(EntityUid uid, float amount)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict["Heat"] = FixedPoint2.New(amount);
        _damageable.TryChangeDamage(uid, damage, ignoreResistances: true);
    }

    /// <summary>Burning wood lights the wood beside it, and a wall of it burns down.</summary>
    private void SpreadFire(Entity<MapGridComponent> ship, Vector2i tile, EntityUid? mat, EntityUid? wall)
    {
        var wallBurns = wall != null && IsBurning(wall.Value);
        if (wallBurns)
            Hurt(wall!.Value, BurnWall);

        if (!wallBurns && (mat == null || !IsBurning(mat.Value)))
            return;

        Kindle(ship, tile, 1f);
        foreach (var way in Neighbours)
        {
            Kindle(ship, tile + way, FireChance);
        }
    }

    private bool IsBurning(EntityUid uid)
    {
        return TryComp<FlammableComponent>(uid, out var fire) && fire.OnFire;
    }

    private void Kindle(Entity<MapGridComponent> ship, Vector2i tile, float chance)
    {
        var wood = new List<EntityUid>();
        var anchored = _map.GetAnchoredEntities(ship, ship.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if ((HasComp<WGRootMatComponent>(uid) || HasComp<WGRootWallComponent>(uid) || HasComp<WGHeartRootComponent>(uid)) && !IsBurning(uid.Value))
                wood.Add(uid.Value);
        }

        if (wood.Count == 0 || !_random.Prob(chance))
            return;

        foreach (var uid in wood)
        {
            _flammable.AdjustFireStacks(uid, 1f, ignite: true);
        }
    }

    #endregion

    #region Clearing and feeding

    private void OnMatReaction(Entity<WGRootMatComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method == ReactionMethod.Touch && Poisons.Contains(args.Reagent.ID))
            Hurt(ent, args.ReagentQuantity.Quantity.Float() * PoisonMat);
    }

    private void OnWallReaction(Entity<WGRootWallComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method == ReactionMethod.Touch && Poisons.Contains(args.Reagent.ID))
            Hurt(ent, args.ReagentQuantity.Quantity.Float() * PoisonWall);
    }

    private void OnMatUsing(Entity<WGRootMatComponent> ent, ref InteractUsingEvent args)
    {
        if (!args.Handled)
            args.Handled = _tools.UseTool(args.Used, args.User, ent, ClearTime, "Welding", new WGClearRootDoAfterEvent(), 1f);
    }

    private void OnWallUsing(Entity<WGRootWallComponent> ent, ref InteractUsingEvent args)
    {
        if (!args.Handled)
            args.Handled = _tools.UseTool(args.Used, args.User, ent, ClearWallTime, "Welding", new WGClearRootDoAfterEvent(), 3f);
    }

    private void OnMatCleared(Entity<WGRootMatComponent> ent, ref WGClearRootDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        QueueDel(ent);
    }

    /// <summary>A root wall someone cleared stays away until a real wall has stood there again.</summary>
    private void OnWallCleared(Entity<WGRootWallComponent> ent, ref WGClearRootDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (TryGetSpot(ent, out var ship, out var tile) && HeartAt(ship, tile) is { } heart && heart.Comp.Tiles.TryGetValue(tile, out var root))
            root.Wall = false;

        QueueDel(ent);
    }

    private void OnMatVerbs(Entity<WGRootMatComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryGetSpot(ent, out var ship, out var tile) || HeartAt(ship, tile) is not { } heart
            || HeartOf(args.User)?.Owner != heart.Owner)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-diona-heart-verb-cut"),
            Message = Loc.GetString("wg-diona-heart-verb-cut-message"),
            Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(CutTime), new WGCutRootDoAfterEvent(), ent, target: ent)
            {
                BreakOnMove = true,
                NeedHand = true,
            }),
        });
    }

    private void OnMatCut(Entity<WGRootMatComponent> ent, ref WGCutRootDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !TryGetSpot(ent, out var ship, out var tile) || HeartAt(ship, tile) is not { } heart)
            return;

        args.Handled = true;
        if (heart.Comp.KeptOut.Count < MaxKeptOut)
            heart.Comp.KeptOut.Add(tile);
        QueueDel(ent);
    }

    /// <summary>A scrap mends the heart and all of its mats a little.</summary>
    private void OnFeed(Entity<WGHeartRootComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Scraps == null || _whitelist.IsWhitelistFail(ent.Comp.Scraps, args.Used))
            return;

        args.Handled = true;
        if (HasComp<StackComponent>(args.Used))
            _stacks.Use(args.Used, 1);
        else
            QueueDel(args.Used);

        Mend(ent, ent.Comp.ScrapHeal);
        if (TryGetSpot(ent, out var ship, out _))
        {
            foreach (var tile in ent.Comp.Tiles.Keys)
            {
                var anchored = _map.GetAnchoredEntities(ship, ship.Comp, tile);
                while (anchored.MoveNext(out var uid))
                {
                    if (HasComp<WGRootMatComponent>(uid))
                        Mend(uid.Value, ent.Comp.ScrapHeal);
                }
            }
        }

        _popup.PopupEntity(Loc.GetString("wg-diona-heart-fed"), ent, args.User);
    }

    private void Mend(EntityUid uid, float amount)
    {
        if (!TryComp<DamageableComponent>(uid, out var damageable) || damageable.TotalDamage <= FixedPoint2.Zero)
            return;

        var share = Math.Min(1f, amount / damageable.TotalDamage.Float());
        _damageable.TryChangeDamage(uid, damageable.Damage * -share, ignoreResistances: true);
    }

    #endregion

    #region Ending

    /// <summary>A starved heart lets go of the tile farthest from it, itself last.</summary>
    private void GoBack(Entity<WGHeartRootComponent> ent, Entity<MapGridComponent> ship)
    {
        ent.Comp.DieBack += Step;
        if (ent.Comp.DieBack < ent.Comp.DieBackTime || ent.Comp.Tiles.Count == 0)
            return;

        ent.Comp.DieBack = 0f;
        var home = _map.TileIndicesFor(ship, ship.Comp, Transform(ent).Coordinates);
        var farthest = ent.Comp.Tiles.Keys.MaxBy(tile => (tile - home).LengthSquared);
        Uncover(ent, ship, farthest, 0f);
        if (ent.Comp.Tiles.Count == 0)
            QueueDel(ent);
    }

    /// <summary>A heart gives a tile up, and the wood there withers in so many seconds.</summary>
    private void Uncover(Entity<WGHeartRootComponent> ent, EntityUid ship, Vector2i tile, float seconds)
    {
        if (ent.Comp.Tiles.Remove(tile))
            EnsureComp<WGRootedShipComponent>(ship).Withering[tile] = seconds;
    }

    private void OnHeartGone(Entity<WGHeartRootComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TryGetSpot(ent, out var ship, out _) || !TryComp<WGRootedShipComponent>(ship, out var rooted))
            return;

        rooted.Hearts.Remove(ent);
        foreach (var tile in ent.Comp.Tiles.Keys)
        {
            rooted.Withering[tile] = _random.NextFloat(Step, WitherTime);
        }
    }

    /// <summary>Counts dead wood down on every grid that has some. A ship asleep in cold storage keeps its own for later.</summary>
    private void Wither()
    {
        var query = EntityQueryEnumerator<WGRootedShipComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out var rooted, out var grid))
        {
            if (rooted.Withering.Count == 0 || _stasis.IsInStasis(uid))
                continue;

            foreach (var (tile, left) in rooted.Withering.ToArray())
            {
                if (left > Step)
                {
                    rooted.Withering[tile] = left - Step;
                    continue;
                }

                rooted.Withering.Remove(tile);
                if (HeartAt(uid, tile) == null)
                    Strip((uid, grid), tile);
            }
        }
    }

    /// <summary>
    /// Takes all living wood off a tile. A floor of it leaves bare lattice, open to space, so that no ship falls in two for it.
    /// </summary>
    private void Strip(Entity<MapGridComponent> ship, Vector2i tile, bool now = false)
    {
        var wood = new List<EntityUid>();
        var anchored = _map.GetAnchoredEntities(ship, ship.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<WGRootMatComponent>(uid) || HasComp<WGRootWallComponent>(uid))
                wood.Add(uid.Value);
            else
                RemComp<WGRootHeldWallComponent>(uid.Value);
        }

        foreach (var uid in wood)
        {
            if (now)
                Del(uid);
            else
                QueueDel(uid);
        }

        if (((ContentTileDefinition) _tiles[_map.GetTileRef(ship, tile).Tile.TypeId]).ID != "WGFloorRoot")
            return;

        _growing = true;
        _map.SetTile(ship, ship.Comp, tile, new Tile(_tiles["Lattice"].TileId));
        _growing = false;
    }

    /// <summary>When a hull breaks, the wood in every piece without its heart withers. The heart may grow the rest back.</summary>
    private void OnSplit(Entity<WGRootedShipComponent> ent, ref GridSplitEvent args)
    {
        foreach (var uid in ent.Comp.Hearts.ToArray())
        {
            if (TerminatingOrDeleted(uid) || !TryComp<WGHeartRootComponent>(uid, out var heart))
            {
                ent.Comp.Hearts.Remove(uid);
                continue;
            }

            var home = Transform(uid).GridUid;
            foreach (var piece in args.NewGrids.Append(args.Grid))
            {
                if (piece == home || TerminatingOrDeleted(piece) || !TryComp<MapGridComponent>(piece, out var grid))
                    continue;

                var left = heart.Tiles.Keys.Where(tile => !_map.GetTileRef(piece, grid, tile).Tile.IsEmpty).ToList();
                if (left.Count == 0)
                    continue;

                var rooted = EnsureComp<WGRootedShipComponent>(piece);
                foreach (var tile in left)
                {
                    rooted.Withering[tile] = WitherTime;
                }
            }

            if (home != ent.Owner)
                ent.Comp.Hearts.Remove(uid);
        }
    }

    /// <summary>
    /// A sold ship keeps none of it, for the lot or for its next owner. It all goes at once: the copy for the lot can start on
    /// this same tick, before anything queued is deleted.
    /// </summary>
    private void OnSold(ref ShipSoldEvent args)
    {
        if (!TryComp<WGRootedShipComponent>(args.Shuttle, out var rooted) || !TryComp<MapGridComponent>(args.Shuttle, out var grid))
            return;

        var tiles = rooted.Withering.Keys.ToHashSet();
        foreach (var uid in rooted.Hearts.ToArray())
        {
            if (!TryComp<WGHeartRootComponent>(uid, out var heart) || Transform(uid).GridUid != args.Shuttle)
                continue;

            tiles.UnionWith(heart.Tiles.Keys);
            heart.Tiles.Clear();
            Del(uid);
        }

        foreach (var tile in tiles)
        {
            Strip((args.Shuttle, grid), tile, true);
        }

        RemComp<WGRootedShipComponent>(args.Shuttle);
    }

    /// <summary>A repair record holds the ship's own walls, and this is none of them.</summary>
    private void OnRepairStore(Entity<WGRootWallComponent> ent, ref ShipRepairStoreQueryEvent args)
    {
        args.Repairable = false;
    }

    #endregion
}
