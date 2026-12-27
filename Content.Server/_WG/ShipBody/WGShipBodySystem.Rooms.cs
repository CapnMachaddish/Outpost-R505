using System.Linq;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Construction.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.ShipBody;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Light.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.ShipBody;

public sealed partial class WGShipBodySystem
{
    private static readonly ProtoId<WGShipGesturePrototype> DockKiss = "WGGestureDockKiss";

    /// <summary>The most tiles read for one gesture in a room, along a way through a deck, and through a whole ship.</summary>
    private const int RoomTiles = 300;
    private const int DeckTiles = 900;
    private const int ShipTiles = 4000;

    /// <summary>The most parts of each kind one message names.</summary>
    private const int MostLamps = 32;
    private const int MostDoors = 10;
    private const int MostScreens = 6;

    /// <summary>How far from the way a lamp can be to light it, in tiles, and how many steps further round.</summary>
    private const float BesideWay = 3f;
    private const int StepsRound = 4;

    /// <summary>How long a ship without a lit lamp is taken to stay dark.</summary>
    private static readonly TimeSpan DarkShipLook = TimeSpan.FromSeconds(5);

    private static readonly Vector2i[] Sides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    /// <summary>What was found from one tile outward, up to the walls.</summary>
    private sealed class Reading
    {
        /// <summary>Every tile reached, walls included: the one before it, and how many steps it is from the start.</summary>
        public readonly Dictionary<Vector2i, (Vector2i From, int Steps)> Reached = new();
        public readonly HashSet<Vector2i> Floor = new();
        public readonly List<EntityUid> Lamps = new();

        /// <summary>Lamps that aren't lit now.</summary>
        public readonly List<EntityUid> DarkLamps = new();
        public readonly List<EntityUid> Doors = new();
        public readonly List<EntityUid> Screens = new();
    }

    /// <summary>
    /// Reads the floor outward from a tile until walls and shut doors stop it, going through <paramref name="doors"/> of those. Stops
    /// early at <paramref name="goal"/>.
    /// </summary>
    private Reading Read(Entity<MapGridComponent> ship, Vector2i start, int doors, int most, Vector2i? goal = null)
    {
        var reading = new Reading();
        var queue = new Queue<(Vector2i Tile, int Doors)>();
        reading.Reached[start] = (start, 0);
        Look(ship, start, reading);
        reading.Floor.Add(start);
        queue.Enqueue((start, 0));
        while (queue.TryDequeue(out var at) && reading.Reached.Count < most)
        {
            if (at.Tile == goal)
                break;

            foreach (var side in Sides)
            {
                var next = at.Tile + side;
                if (reading.Reached.ContainsKey(next) || !_map.TryGetTileRef(ship, ship.Comp, next, out var tile) || tile.Tile.IsEmpty)
                    continue;

                reading.Reached[next] = (at.Tile, reading.Reached[at.Tile].Steps + 1);
                var (wall, door) = Look(ship, next, reading);
                if (next == goal)
                    return reading;

                if (wall || door && at.Doors >= doors)
                    continue;

                reading.Floor.Add(next);
                queue.Enqueue((next, at.Doors + (door ? 1 : 0)));
            }
        }

        return reading;
    }

    /// <summary>Notes the parts on a tile, and whether a wall or a shut door closes it.</summary>
    private (bool Wall, bool Door) Look(Entity<MapGridComponent> ship, Vector2i tile, Reading reading)
    {
        var wall = false;
        var shut = false;
        var anchored = _map.GetAnchoredEntities(ship.Owner, ship.Comp, tile);
        while (anchored.MoveNext(out var found))
        {
            var uid = found.Value;
            if (TryComp<PoweredLightComponent>(uid, out var light))
            {
                (light.CurrentLit ? reading.Lamps : reading.DarkLamps).Add(uid);
            }
            else if (TryComp<DoorComponent>(uid, out var door))
            {
                reading.Doors.Add(uid);
                shut |= door.State != DoorState.Open;
            }
            else if (HasComp<ComputerComponent>(uid))
            {
                if (_power.IsPowered(uid))
                    reading.Screens.Add(uid);
            }
            else
            {
                wall |= IsWall(uid);
            }
        }

        return (wall && !shut, shut);
    }

    /// <summary>Whether something closes the whole of its tile. A thin pane doesn't.</summary>
    private bool IsWall(EntityUid uid)
    {
        return TryComp<AirtightComponent>(uid, out var airtight)
               && airtight.AirBlocked
               && airtight.AirBlockedDirection == AtmosDirection.All;
    }

    /// <summary>
    /// Fills in which parts take a gesture, and what plays the lamps' part. In a room without a working lamp that is its doors, then its
    /// screens, then a knock in the hull, so a ship without power can still nod.
    /// </summary>
    private void FindParts(Entity<MapGridComponent> ship, WGShipGesturePrototype gesture, WGShipGestureEvent msg, EntityUid? target, Vector2 view)
    {
        if (gesture.Route != WGGestureRoute.None)
        {
            var goal = gesture.Route == WGGestureRoute.ToTarget && target is { } to ? Transform(to).LocalPosition : view;
            FindWay(ship, msg, goal, gesture.Reach == WGGestureReach.Ship ? ShipTiles : DeckTiles);
        }
        else if (gesture.Reach == WGGestureReach.Ship)
        {
            FindShipParts(ship, gesture, msg);
        }
        else
        {
            var deck = gesture.Reach == WGGestureReach.Deck;
            var room = Read(ship, target == null ? Tile(ship, msg.Place) : InFront(ship, Tile(ship, msg.Place), view), deck ? 1 : 0, deck ? DeckTiles : RoomTiles);
            msg.Lamps = Nearest(room.Lamps, msg.Place, MostLamps);
            msg.Doors = Nearest(room.Doors, msg.Place, MostDoors);
            msg.Screens = Nearest(room.Screens, msg.Place, MostScreens);
        }

        msg.Lead = Lead(ship, msg);
    }

    /// <summary>
    /// A gesture of the whole ship names no lamps, as each client takes those it can see. Named are only the locks for what a ship shows
    /// others, and the helms.
    /// </summary>
    private void FindShipParts(Entity<MapGridComponent> ship, WGShipGesturePrototype gesture, WGShipGestureEvent msg)
    {
        if (gesture.Outside)
        {
            var locks = new List<EntityUid>();
            var docks = EntityQueryEnumerator<DockingComponent, TransformComponent>();
            while (docks.MoveNext(out var uid, out var dock, out var xform))
            {
                if (xform.GridUid != ship.Owner)
                    continue;

                if (gesture.ID != DockKiss.Id)
                {
                    locks.Add(uid);
                }
                else if (dock.DockedWith is { } other && !TerminatingOrDeleted(other))
                {
                    locks.Add(uid);
                    locks.Add(other);
                }
            }

            msg.Doors = GetNetEntityList(locks.Take(MostDoors * 2).ToList());
        }

        if (gesture.Tracks.Exists(track => track.Part == WGGesturePart.Screens))
        {
            var helms = new List<EntityUid>();
            var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == ship.Owner)
                    helms.Add(uid);
            }

            msg.Screens = Nearest(helms, msg.Place, MostScreens);
        }
    }

    /// <summary>Lists the lamps and doors along the way on foot to a place, from the gesture's own place on.</summary>
    private void FindWay(Entity<MapGridComponent> ship, WGShipGestureEvent msg, Vector2 goal, int most)
    {
        var end = Tile(ship, goal);
        var reading = Read(ship, Tile(ship, msg.Place), int.MaxValue, most, end);
        var way = new List<Vector2i>();
        if (reading.Reached.ContainsKey(end))
        {
            for (var at = end; ; at = reading.Reached[at].From)
            {
                way.Add(at);
                if (reading.Reached[at].Steps == 0)
                    break;
            }

            way.Reverse();
        }

        msg.Lamps = Along(ship, reading, reading.Lamps, way, MostLamps);
        msg.Doors = Along(ship, reading, reading.Doors, way, MostDoors);
        msg.Screens = new List<NetEntity>();
    }

    /// <summary>The parts beside a way, in the order it passes them.</summary>
    private List<NetEntity> Along(Entity<MapGridComponent> ship, Reading reading, List<EntityUid> parts, List<Vector2i> way, int most)
    {
        var found = new List<(int At, EntityUid Part)>();
        foreach (var part in parts)
        {
            var tile = _map.LocalToTile(ship, ship.Comp, Transform(part).Coordinates);
            if (!reading.Reached.TryGetValue(tile, out var reached))
                continue;

            var nearest = BesideWay * BesideWay + 0.01f;
            var at = -1;
            for (var i = 0; i < way.Count; i++)
            {
                var distance = (float) (way[i] - tile).LengthSquared;
                if (distance >= nearest || Math.Abs(reached.Steps - i) > StepsRound)
                    continue;

                nearest = distance;
                at = i;
            }

            if (at >= 0)
                found.Add((at, part));
        }

        return GetNetEntityList(found.OrderBy(entry => entry.At).Take(most).Select(entry => entry.Part).ToList());
    }

    private List<NetEntity> Nearest(List<EntityUid> parts, Vector2 place, int most)
    {
        return GetNetEntityList(parts.OrderBy(uid => (Transform(uid).LocalPosition - place).LengthSquared()).Take(most).ToList());
    }

    private WGGesturePart Lead(Entity<MapGridComponent> ship, WGShipGestureEvent msg)
    {
        if (msg.Lamps == null)
            return HasLitLamp(ship) ? WGGesturePart.Lamps : WGGesturePart.Hull;

        if (msg.Lamps.Count > 0)
            return WGGesturePart.Lamps;

        if (msg.Doors != null && msg.Doors.Exists(door => HasStrip(GetEntity(door))))
            return WGGesturePart.Doors;

        return msg.Screens is { Count: > 0 } ? WGGesturePart.Screens : WGGesturePart.Hull;
    }

    /// <summary>
    /// Whether any lamp of a ship is lit. The one found last time is asked first; only when it went out are the ship's own parts gone
    /// through, up to the first lit lamp, and in a dark ship at most every few seconds.
    /// </summary>
    private bool HasLitLamp(Entity<MapGridComponent> ship)
    {
        if (!TryComp<WGShipMindComponent>(ship, out var mind))
            return false;

        if (mind.LitLamp is { } known && !TerminatingOrDeleted(known) && Transform(known).GridUid == ship.Owner
            && TryComp<PoweredLightComponent>(known, out var lamp) && lamp.CurrentLit)
            return true;

        mind.LitLamp = null;
        if (_timing.CurTime < mind.NextLampLook)
            return false;

        var parts = Transform(ship).ChildEnumerator;
        while (parts.MoveNext(out var part))
        {
            if (!TryComp<PoweredLightComponent>(part, out var light) || !light.CurrentLit)
                continue;

            mind.LitLamp = part;
            return true;
        }

        mind.NextLampLook = _timing.CurTime + DarkShipLook;
        return false;
    }

    /// <summary>For a thing that hangs in a wall, the tile beside it that is nearest to the view.</summary>
    private Vector2i InFront(Entity<MapGridComponent> ship, Vector2i tile, Vector2 view)
    {
        if (!Blocks(ship, tile))
            return tile;

        var best = tile;
        var nearest = float.MaxValue;
        foreach (var side in Sides)
        {
            var next = tile + side;
            if (!_map.TryGetTileRef(ship, ship.Comp, next, out var found) || found.Tile.IsEmpty || Blocks(ship, next))
                continue;

            var distance = (_map.GridTileToLocal(ship, ship.Comp, next).Position - view).LengthSquared();
            if (distance >= nearest)
                continue;

            nearest = distance;
            best = next;
        }

        return best;
    }

    /// <summary>Whether a door has lights of its own, and power for them.</summary>
    private bool HasStrip(EntityUid door) => HasComp<AirlockComponent>(door) && _power.IsPowered(door);

    private Vector2i Tile(Entity<MapGridComponent> ship, Vector2 place)
    {
        return _map.LocalToTile(ship, ship.Comp, new EntityCoordinates(ship, place));
    }
}
