using Content.Server._CE.ZLevels.Flight;
using Content.Server._WG.Perch;
using Content.Shared._CE.ZLevels.Flight;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.Perch;
using Content.Shared._WG.RaceHarpy.Perch;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceHarpy.Perch;

/// <summary>
/// A Harpy's way onto a perch: out of the air, under open sky. The sitting itself is the Perch module's. It comes down on
/// the side it flew in from and takes off from there too, so a perch is no way past a wall, a window, a door or a railing.
/// </summary>
public sealed partial class WGSkyPerchSystem : EntitySystem
{
    [Dependency] private CEZFlightSystem _flight = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGHarpyBodySystem _body = default!;
    [Dependency] private WGOpenSkySystem _sky = default!;
    [Dependency] private WGPerchSystem _perch = default!;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/arrow-down.svg.192dpi.png"));

    /// <summary>The furthest from its perch a Harpy comes down, in tiles. The Perch module reaches as far.</summary>
    private const float WayBackReach = 1.8f;

    /// <summary>How near its perch someone still counts as on it, in tiles.</summary>
    private const float OnSpot = 0.4f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkyPercherComponent, CEFlightStartedEvent>(OnFlightStarted);
        SubscribeLocalEvent<WGSkyPercherComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<WGSkyPercherComponent, WGPerchEndedEvent>(OnPerchEnded);
        SubscribeLocalEvent<WGSkyPercherComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGSkyPercherComponent, WGPerchTakeOffEvent>(OnTakeOff);
    }

    private void OnGetVerbs(Entity<WGSkyPercherComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !_perch.IsFurniture(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-harpy-perch-verb"),
            Message = Loc.GetString("wg-harpy-perch-verb-message"),
            Icon = Icon,
            Act = () => TryLand(ent, target),
        });
    }

    /// <summary>Lands a flying Harpy on something tall, or says why not.</summary>
    public bool TryLand(Entity<WGSkyPercherComponent> ent, EntityUid spot)
    {
        if (!_perch.IsFurniture(spot) || !_body.CanAct(ent))
            return false;

        if (Refusal(ent, spot) is { } refusal)
        {
            _body.Tell(ent, refusal);
            return false;
        }

        if (FindWayBack(ent, spot) is not { } way)
        {
            _body.Tell(ent, "wg-harpy-perch-no-way-back");
            return false;
        }

        if (!_perch.TrySit(ent, spot, way))
            return false;

        ent.Comp.WayBack = way;
        _flight.DeactivateFlight(ent.Owner);
        _popup.PopupEntity(Loc.GetString("wg-harpy-perch-land", ("user", Identity.Entity(ent, EntityManager)), ("spot", spot)), ent);
        return true;
    }

    private LocId? Refusal(Entity<WGSkyPercherComponent> ent, EntityUid spot)
    {
        if (_perch.WhyNot(ent, spot) is { } refusal)
            return refusal;

        if (!TryComp<CEZFlyerComponent>(ent, out var flyer) || !flyer.Active)
            return "wg-harpy-perch-grounded";

        if (!_interaction.InRangeUnobstructed(ent.Owner, spot, ent.Comp.Reach))
            return "wg-harpy-refuse-far";

        if (!_sky.IsOpen(spot))
            return "wg-harpy-perch-roof";

        return null;
    }

    #region The way back

    private void OnFlightStarted(Entity<WGSkyPercherComponent> ent, ref CEFlightStartedEvent args)
    {
        ent.Comp.LastTile = null;
        ent.Comp.LastFloor = null;
        NoteFloor(ent);
    }

    private void OnMove(Entity<WGSkyPercherComponent> ent, ref MoveEvent args)
    {
        if (TryComp<CEZFlyerComponent>(ent, out var flyer) && flyer.Active)
            NoteFloor(ent);
    }

    /// <summary>Remembers the floor under a flying Harpy, once for each tile.</summary>
    private void NoteFloor(Entity<WGSkyPercherComponent> ent)
    {
        if (!_turf.TryGetTileRef(_transform.GetMoverCoordinates(ent), out var tile) || tile == ent.Comp.LastTile)
            return;

        ent.Comp.LastTile = tile;
        var middle = _turf.GetTileCenter(tile.Value);
        if (CanStand(middle))
            ent.Comp.LastFloor = middle;
    }

    /// <summary>
    /// Where it will come down: here, or else the last floor it flew over, if that is near the perch with nothing between.
    /// Null over water, lava or stairs with no such floor.
    /// </summary>
    private EntityCoordinates? FindWayBack(Entity<WGSkyPercherComponent> ent, EntityUid spot)
    {
        var here = _transform.GetMoverCoordinates(ent);
        if (CanStand(here))
            return here;

        if (ent.Comp.LastFloor is not { } floor || !floor.IsValid(EntityManager) || !CanStand(floor)
            || !_transform.InRange(_transform.GetMoverCoordinates(spot), floor, WayBackReach) || !IsSameSide(here, floor, ent))
            return null;

        return floor;
    }

    /// <summary>A floor that holds it: no lava, water, drop or stairs, and nothing solid in the way.</summary>
    private bool CanStand(EntityCoordinates where)
    {
        return _turf.TryGetTileRef(where, out var tile) && _perch.IsSafeFloor(tile.Value)
               && !_turf.IsTileBlocked(tile.Value, CollisionGroup.MobMask);
    }

    /// <summary>
    /// Whether nothing that would stop someone on foot stands between two places. The perch counts too: it may be what
    /// fills a gap in a wall.
    /// </summary>
    private bool IsSameSide(EntityCoordinates from, EntityCoordinates to, EntityUid harpy)
    {
        return _interaction.InRangeUnobstructed(_transform.ToMapCoordinates(from), _transform.ToMapCoordinates(to), 0f,
            CollisionGroup.MobMask, uid => uid == harpy);
    }

    /// <summary>
    /// If its way back was blocked meanwhile, the Perch module lands it on any free tile beside the perch. This puts it back
    /// on the side it came from. With no room at all on that side it stays up there.
    /// </summary>
    private void OnPerchEnded(Entity<WGSkyPercherComponent> ent, ref WGPerchEndedEvent args)
    {
        var way = ent.Comp.WayBack;
        ent.Comp.WayBack = null;
        if (args.End == WGPerchEnd.Gone || way is not { } from || !from.IsValid(EntityManager))
            return;

        var here = _transform.GetMoverCoordinates(ent);
        var stuck = !TerminatingOrDeleted(args.Spot) && _transform.InRange(here, _transform.GetMoverCoordinates(args.Spot), OnSpot);
        if (!stuck && IsSameSide(from, here, ent))
            return;

        if (FindFloorNear(from, ent) is { } floor)
        {
            _transform.SetCoordinates(ent, floor);
            return;
        }

        // A perch that is gone or stands open is no barrier any more.
        if (TerminatingOrDeleted(args.Spot))
            return;

        _transform.SetCoordinates(ent, _transform.GetMoverCoordinates(args.Spot));
        if (args.End == WGPerchEnd.Saved || !_perch.TrySit(ent, args.Spot, from))
            return;

        ent.Comp.WayBack = from;
        _body.Tell(ent, "wg-harpy-perch-walled-in");
    }

    private EntityCoordinates? FindFloorNear(EntityCoordinates from, EntityUid harpy)
    {
        if (CanStand(from))
            return from;

        if (!_turf.TryGetTileRef(from, out var tile) || !TryComp<MapGridComponent>(tile.Value.GridUid, out var grid))
            return null;

        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                var beside = _maps.GridTileToLocal(tile.Value.GridUid, grid, tile.Value.GridIndices + new Vector2i(x, y));
                if (CanStand(beside) && IsSameSide(from, beside, harpy))
                    return beside;
            }
        }

        // Something stands on every floor there. It is pushed out on that side, unless it is a wall or a hazard by now.
        return _turf.IsTileBlocked(tile.Value, CollisionGroup.Impassable) || !_perch.IsSafeFloor(tile.Value) ? null : from;
    }

    #endregion

    private void OnTakeOff(Entity<WGSkyPercherComponent> ent, ref WGPerchTakeOffEvent args)
    {
        TryTakeOff(ent);
    }

    /// <summary>Leaves the perch and flies at once.</summary>
    public bool TryTakeOff(EntityUid uid)
    {
        return _body.CanAct(uid) && _perch.Leave(uid) && !HasComp<WGPerchedComponent>(uid) && _flight.TryActivateFlight(uid);
    }
}