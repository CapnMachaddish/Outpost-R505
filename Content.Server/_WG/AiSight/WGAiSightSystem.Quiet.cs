using Content.Server.Administration.Logs;
using Content.Shared._WG.AiSight;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Toilet.Components;
using Content.Shared.Verbs;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server._WG.AiSight;

/// <summary>
/// Quiet rooms hold no eyes but cameras. A room is one with a toilet in it, or the smaller side of a door marked private.
/// Its outline comes from the ship's nav map, so an open door doesn't join two rooms. Fire or a leak in one lifts it for
/// as long as it lasts.
/// </summary>
public sealed partial class WGAiSightSystem
{
    /// <summary>The largest room a door can make private, in tiles. More than this isn't a room but the ship.</summary>
    public const int MaxPrivateRoom = 150;

    /// <summary>The largest washroom. A toilet in a larger one is quiet for a tile round it.</summary>
    private const int MaxWashroom = 40;

    private const int MaxBurning = 64;

    private static readonly TimeSpan QuietInterval = TimeSpan.FromSeconds(1);

    private static readonly SpriteSpecifier PrivateIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/eye-low-vision.svg.192dpi.png"));

    private static readonly Vector2i[] Sides = { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right };

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGShipAccessSystem _access = default!;

    private readonly Queue<Vector2i> _toFill = new();
    private readonly List<Vector2i> _trouble = new();

    private void InitializeQuiet()
    {
        SubscribeLocalEvent<NavMapDoorComponent, GetVerbsEvent<Verb>>(OnDoorVerbs);
        SubscribeLocalEvent<WGPrivateDoorComponent, ExaminedEvent>(OnPrivateExamined);
        SubscribeLocalEvent<WGPrivateDoorComponent, ComponentShutdown>(OnPrivateShutdown);
    }

    private void OnDoorVerbs(Entity<NavMapDoorComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!_quietOn
            || !args.CanInteract
            || !args.CanAccess
            || Transform(ent).GridUid is not { } grid
            || !_access.IsOwner(args.User, grid))
            return;

        var user = args.User;
        var marked = HasComp<WGPrivateDoorComponent>(ent);
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(marked ? "wg-ai-quiet-verb-unmark" : "wg-ai-quiet-verb-mark"),
            Message = Loc.GetString("wg-ai-quiet-verb-message"),
            Icon = PrivateIcon,
            Act = () => SetPrivate(ent, !marked, user),
        });
    }

    /// <summary>Marks a door private or takes the mark off. False if it leads into no room small enough.</summary>
    public bool SetPrivate(EntityUid door, bool marked, EntityUid? user = null)
    {
        if (TerminatingOrDeleted(door) || Transform(door).GridUid is not { } grid || HasComp<WGPrivateDoorComponent>(door) == marked)
            return false;

        if (!marked)
        {
            RemComp<WGPrivateDoorComponent>(door);
        }
        else
        {
            _navMap.WGEnsurePlan(grid);
            if (!TryComp<NavMapComponent>(grid, out var plan)
                || !TryComp<MapGridComponent>(grid, out var map)
                || RoomBehind(plan, _map.LocalToTile(grid, map, Transform(door).Coordinates)) == null)
            {
                if (user != null)
                    _popup.PopupEntity(Loc.GetString("wg-ai-quiet-no-room"), door, user.Value, PopupType.MediumCaution);
                return false;
            }

            AddComp<WGPrivateDoorComponent>(door);
        }

        if (_ships.TryGetValue(grid, out var ship))
            ship.QuietChanged = true;

        if (user == null)
            return true;

        _popup.PopupEntity(Loc.GetString(marked ? "wg-ai-quiet-marked" : "wg-ai-quiet-unmarked"), door, user.Value);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(user.Value):player} {(marked ? "marked" : "unmarked")} {ToPrettyString(door):door} as private");
        return true;
    }

    private void OnPrivateExamined(Entity<WGPrivateDoorComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-ai-quiet-examine"));
    }

    private void OnPrivateShutdown(Entity<WGPrivateDoorComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp(ent.Owner, out TransformComponent? xform) && xform.GridUid is { } grid && _ships.TryGetValue(grid, out var ship))
            ship.QuietChanged = true;
    }

    /// <summary>Once a second: finds the rooms again if walls or marks changed, and lifts those in trouble.</summary>
    private void UpdateQuiet(ShipSight ship, TimeSpan now)
    {
        if (!_quietOn || !_eyesOn || now < ship.NextQuiet)
            return;

        ship.NextQuiet = now + QuietInterval;
        if (ship.QuietChanged)
        {
            ship.QuietChanged = false;
            FindQuietRooms(ship);
        }

        // Nothing to hide and nothing hidden: no need to ask atmos.
        if (ship.QuietRooms.Count == 0)
        {
            ship.Map.SetQuiet(new HashSet<Vector2i>());
            return;
        }

        _trouble.Clear();
        _atmos.WGVentingHoles(ship.Ship, _trouble);
        _atmos.WGBurningTiles(ship.Ship, _trouble, _trouble.Count + MaxBurning);

        var quiet = new HashSet<Vector2i>();
        foreach (var room in ship.QuietRooms)
        {
            if (!InTrouble(room))
                quiet.UnionWith(room);
        }

        ship.Map.SetQuiet(quiet);
    }

    /// <summary>Whether something burns or leaks in a room, or in the wall round it.</summary>
    private bool InTrouble(HashSet<Vector2i> room)
    {
        foreach (var tile in _trouble)
        {
            if (room.Contains(tile))
                return true;

            foreach (var side in Sides)
            {
                if (room.Contains(tile + side))
                    return true;
            }
        }

        return false;
    }

    private void FindQuietRooms(ShipSight ship)
    {
        ship.QuietRooms.Clear();
        if (!TryComp<NavMapComponent>(ship.Ship, out var plan) || !TryComp<MapGridComponent>(ship.Ship, out var grid))
            return;

        var doors = EntityQueryEnumerator<WGPrivateDoorComponent, TransformComponent>();
        while (doors.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == ship.Ship && RoomBehind(plan, _map.LocalToTile(ship.Ship, grid, xform.Coordinates)) is { } room)
                ship.QuietRooms.Add(room);
        }

        var toilets = EntityQueryEnumerator<ToiletComponent, TransformComponent>();
        while (toilets.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid != ship.Ship)
                continue;

            var tile = _map.LocalToTile(ship.Ship, grid, xform.Coordinates);
            if (Fill(plan, tile, MaxWashroom) is not { } room)
            {
                room = new HashSet<Vector2i>();
                for (var x = -1; x <= 1; x++)
                {
                    for (var y = -1; y <= 1; y++)
                    {
                        room.Add(tile + new Vector2i(x, y));
                    }
                }
            }

            ship.QuietRooms.Add(room);
        }
    }

    /// <summary>The smallest room a door leads into, or null if none is small enough.</summary>
    private HashSet<Vector2i>? RoomBehind(NavMapComponent plan, Vector2i door)
    {
        HashSet<Vector2i>? best = null;
        foreach (var side in Sides)
        {
            if (Fill(plan, door + side, MaxPrivateRoom) is { } room && (best == null || room.Count < best.Count))
                best = room;
        }

        return best;
    }

    /// <summary>The floor reached from a tile without crossing a wall, a window or a door. Null for no floor, or for more than the limit.</summary>
    private HashSet<Vector2i>? Fill(NavMapComponent plan, Vector2i start, int limit)
    {
        if (!IsFloor(plan, start))
            return null;

        var room = new HashSet<Vector2i> { start };
        _toFill.Clear();
        _toFill.Enqueue(start);
        while (_toFill.TryDequeue(out var tile))
        {
            foreach (var side in Sides)
            {
                var next = tile + side;
                if (!IsFloor(plan, next) || !room.Add(next))
                    continue;

                if (room.Count > limit)
                    return null;

                _toFill.Enqueue(next);
            }
        }

        return room;
    }

    private static bool IsFloor(NavMapComponent plan, Vector2i tile)
    {
        if (!plan.Chunks.TryGetValue(WGSightMap.Chunk(tile), out var chunk))
            return false;

        var data = chunk.TileData[SharedNavMapSystem.GetTileIndex(SharedMapSystem.GetChunkRelative(tile, SharedNavMapSystem.ChunkSize))];
        return (data & SharedNavMapSystem.FloorMask) != 0
            && (data & SharedNavMapSystem.WallMask) != SharedNavMapSystem.WallMask
            && (data & SharedNavMapSystem.AirlockMask) == 0;
    }
}
