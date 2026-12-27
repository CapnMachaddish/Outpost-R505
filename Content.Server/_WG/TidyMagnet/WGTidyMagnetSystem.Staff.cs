using System.Numerics;
using Content.Server._WG.Shipyard;
using Content.Server.Power.Components;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Database;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.TidyMagnet;

/// <summary>Staff placing and removing station magnets in a round, from the right-click menu.</summary>
public sealed partial class WGTidyMagnetSystem
{
    private static readonly EntProtoId StationMagnet = "WGTidyMagnet";
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";

    private static readonly SpriteSpecifier PlaceIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/thumbtack.svg.192dpi.png"));

    private static readonly SpriteSpecifier RemoveIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/xmark.svg.192dpi.png"));

    private void InitializeStaff()
    {
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnAdminVerbs);
        SubscribeLocalEvent<WGHullCopyEvent>(OnHullCopy);
    }

    /// <summary>Keeps staff's magnets out of a ship's resale copy, or its next owner would have one nobody can break.</summary>
    private void OnHullCopy(ref WGHullCopyEvent args)
    {
        var found = new List<EntityUid>();
        // All: a sold hull waits on a paused map.
        var query = AllEntityQuery<WGTidyMagnetComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var magnet, out var xform))
        {
            if (magnet.StaffOnly && xform.GridUid == args.Grid)
                found.Add(uid);
        }

        foreach (var uid in found)
        {
            Del(uid);
        }
    }

    /// <summary>What a magnet's wiring gives it: no cable in reach, a cable whose APC is dead, or power.</summary>
    internal enum Wiring : byte
    {
        None,
        Dead,
        Live,
    }

    /// <summary>Looks at the APCs behind the cable a machine is on. Its own power is only settled a tick after it is placed.</summary>
    internal Wiring WiringOf(EntityUid machine)
    {
        if (!TryComp<ApcPowerReceiverComponent>(machine, out var receiver) || receiver.Provider is not { } provider)
            return Wiring.None;

        if (provider.Net is not { } net)
            return Wiring.Dead;

        var query = AllEntityQuery<ApcComponent, PowerNetworkBatteryComponent, BatteryComponent>();
        while (query.MoveNext(out _, out var apc, out var supply, out var battery))
        {
            // The battery itself: the power net only copies its charge every half second.
            if (ReferenceEquals(apc.Net, net) && apc.MainBreakerEnabled &&
                (battery.CurrentCharge > 0f || supply.CurrentReceiving > 0f))
                return Wiring.Live;
        }

        return Wiring.Dead;
    }

    /// <summary>
    /// Offers to place a magnet on a wall, or from the admin's own body or ghost on the wall beside the tile they are on,
    /// and to remove a station's magnet.
    /// </summary>
    private void OnAdminVerbs(GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        var target = args.Target;
        var isMagnet = TryComp<WGTidyMagnetComponent>(target, out var magnet) && magnet.StaffOnly;
        var isWall = !isMagnet && (user == target || _tag.HasTag(target, WallTag) && Transform(target).Anchored);
        if (!isMagnet && !isWall || !IsStaff(user))
            return;

        args.Verbs.Add(isMagnet
            ? new Verb
            {
                Text = Loc.GetString("wg-tidy-magnet-verb-remove"),
                Message = Loc.GetString("wg-tidy-magnet-verb-remove-message"),
                Category = VerbCategory.Admin,
                Icon = RemoveIcon,
                Act = () => Remove(user, target),
                Impact = LogImpact.Medium,
            }
            : new Verb
            {
                Text = Loc.GetString("wg-tidy-magnet-verb-place"),
                Message = Loc.GetString("wg-tidy-magnet-verb-place-message"),
                Category = VerbCategory.Admin,
                Icon = PlaceIcon,
                Act = () => Place(user, target),
                Impact = LogImpact.Medium,
            });
    }

    /// <summary>
    /// Places a station magnet on a wall, facing the open side nearest the admin, and opens its window to pick a drop-off.
    /// It does nothing until it has one. Returns the magnet, or null if there is no wall with an open side.
    /// </summary>
    internal EntityUid? Place(EntityUid user, EntityUid at)
    {
        if (!IsStaff(user) || TerminatingOrDeleted(at))
            return null;

        if (Transform(at).GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
        {
            _popup.PopupCursor(Loc.GetString("wg-tidy-magnet-place-no-wall"), user, PopupType.MediumCaution);
            return null;
        }

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        var tile = _map.LocalToTile(grid, grid.Comp, _transform.WithEntityId(Transform(at).Coordinates, grid));
        var near = _map.WorldToLocal(grid, grid.Comp, _transform.GetWorldPosition(user));
        if ((HasWall(grid, tile) ? FaceOf(grid, tile, near) : WallBeside(grid, tile, near)) is not { } spot)
        {
            _popup.PopupCursor(Loc.GetString("wg-tidy-magnet-place-no-wall"), user, PopupType.MediumCaution);
            return null;
        }

        var uid = SpawnAttachedTo(StationMagnet, _map.GridTileToLocal(grid, grid.Comp, spot.Wall), rotation: spot.Facing.ToAngle());
        var magnet = Comp<WGTidyMagnetComponent>(uid);
        magnet.PlacedThisRound = true;
        magnet.PickFor = user;
        // It mustn't start on the tile in front before anybody chose that.
        magnet.TargetLost = true;

        // Like the contract boards and other fixtures staff put up, it doesn't need wiring. It uses a cable that is there.
        var wiring = WiringOf(uid);
        if (wiring == Wiring.None && TryComp<ApcPowerReceiverComponent>(uid, out var receiver))
            receiver.NeedsPower = false;

        _adminLog.Add(LogType.EntitySpawn, LogImpact.Medium,
            $"{ToPrettyString(user):player} placed {ToPrettyString(uid):magnet} at {Transform(uid).Coordinates}");
        _popup.PopupCursor(Loc.GetString(wiring switch
        {
            Wiring.Live => "wg-tidy-magnet-placed",
            Wiring.Dead => "wg-tidy-magnet-placed-dead",
            _ => "wg-tidy-magnet-placed-no-power",
        }), user, wiring == Wiring.Dead ? PopupType.MediumCaution : PopupType.Medium);
        _ui.OpenUi(uid, WGTidyMagnetUiKey.Key, user);
        return uid;
    }

    /// <summary>Removes a station magnet. What it held stays where it lay, and so does its pile.</summary>
    internal bool Remove(EntityUid user, EntityUid magnet)
    {
        if (!IsStaff(user) || TerminatingOrDeleted(magnet) || CompOrNull<WGTidyMagnetComponent>(magnet)?.StaffOnly != true)
            return false;

        _adminLog.Add(LogType.EntityDelete, LogImpact.Medium,
            $"{ToPrettyString(user):player} removed {ToPrettyString(magnet):magnet} at {Transform(magnet).Coordinates}");
        QueueDel(magnet);
        return true;
    }

    /// <summary>The nearest wall beside a tile, with the side that faces the tile.</summary>
    private (Vector2i Wall, Direction Facing)? WallBeside(Entity<MapGridComponent> grid, Vector2i tile, Vector2 near)
    {
        (Vector2i, Direction)? best = null;
        var distance = float.PositiveInfinity;
        if (!IsOpenFloor(grid, tile))
            return null;

        foreach (var direction in Cardinals)
        {
            var wall = tile + direction.ToIntVec();
            if (!HasWall(grid, wall) || Distance(wall, near) >= distance)
                continue;

            distance = Distance(wall, near);
            best = (wall, direction.GetOpposite());
        }

        return best;
    }

    /// <summary>The open side of a wall nearest to a place.</summary>
    private (Vector2i Wall, Direction Facing)? FaceOf(Entity<MapGridComponent> grid, Vector2i wall, Vector2 near)
    {
        (Vector2i, Direction)? best = null;
        var distance = float.PositiveInfinity;
        foreach (var direction in Cardinals)
        {
            var side = wall + direction.ToIntVec();
            if (!IsOpenFloor(grid, side) || Distance(side, near) >= distance)
                continue;

            distance = Distance(side, near);
            best = (wall, direction);
        }

        return best;
    }

    private static readonly Direction[] Cardinals = { Direction.South, Direction.East, Direction.North, Direction.West };

    private static float Distance(Vector2i tile, Vector2 place)
    {
        return (new Vector2(tile.X + 0.5f, tile.Y + 0.5f) - place).LengthSquared();
    }

    private bool IsOpenFloor(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return _map.TryGetTileRef(grid, grid.Comp, tile, out var floor) && !floor.Tile.IsEmpty &&
               !_turf.IsTileBlocked(floor, CollisionGroup.Impassable);
    }

    private bool HasWall(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (_tag.HasTag(uid.Value, WallTag))
                return true;
        }

        return false;
    }
}
