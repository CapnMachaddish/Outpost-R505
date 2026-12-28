using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Unstuck;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Unstuck;

/// <summary>
/// Frees a player whose body is wedged in a wall or other solid structure by moving them to the nearest clear floor.
/// </summary>
public sealed partial class WGUnstuckSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private BodyRigShapeSystem _shape = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VehicleInteriorSystem _vehicleInterior = default!;

    /// <summary>How far, in tiles, the first search for clear floor reaches.</summary>
    private const int SearchRadius = 5;

    /// <summary>How far, in tiles, the second search reaches when the first finds nothing.</summary>
    private const int WideSearchRadius = 10;

    /// <summary>How deep the body must sit inside a structure to count as stuck, so standing against a wall doesn't.</summary>
    private const float EmbedDepth = 0.1f;

    /// <summary>How far a body may touch a structure at its destination: a resting contact, not a wedge.</summary>
    private const float ContactSlop = 0.01f;

    /// <summary>Tiles within this much of the same distance count as a tie, which breathable air breaks.</summary>
    private const float TieDistance = 0.05f;

    /// <summary>How close, as a share of the line, two grid crossings must be to count as passing through a corner.</summary>
    private const float CornerEpsilon = 1e-5f;

    /// <summary>How far apart, in metres, the places tried on the way back to where someone came from are.</summary>
    private const float BackOutStep = 0.2f;

    /// <summary>How far past its outermost tiles something anchored to a grid may reach, such as hull armor.</summary>
    private const float GridOverhang = 1f;

    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(30);

    private readonly Dictionary<NetUserId, TimeSpan> _nextUse = new();
    private readonly HashSet<EntityUid> _intersecting = new();
    private readonly List<(EntityUid Uid, TransformComponent Xform)> _watched = new();
    private List<Entity<MapGridComponent>> _nearGrids = new();

    private EntityQuery<FixturesComponent> _fixturesQuery;
    private EntityQuery<MapGridComponent> _gridQuery;
    private EntityQuery<PhysicsComponent> _physicsQuery;

    public override void Initialize()
    {
        base.Initialize();

        _fixturesQuery = GetEntityQuery<FixturesComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();

        SubscribeNetworkEvent<WGUnstuckRequestEvent>(OnRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _nextUse.Clear());
    }

    private void OnRequest(WGUnstuckRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (session.AttachedEntity is not { } user)
            return;

        if (!_admin.IsAdmin(session) && _nextUse.TryGetValue(session.UserId, out var next) && _timing.CurTime < next)
        {
            var seconds = (int) Math.Ceiling((next - _timing.CurTime).TotalSeconds);
            _popup.PopupEntity(Loc.GetString("wg-unstuck-cooldown", ("seconds", seconds)), user, user, PopupType.SmallCaution);
            return;
        }

        if (!TryUnstuck(user, out var message))
        {
            _popup.PopupEntity(message, user, user, PopupType.SmallCaution);
            return;
        }

        _nextUse[session.UserId] = _timing.CurTime + Cooldown;
        _popup.PopupEntity(message, user, user);
    }

    /// <summary>
    /// Puts the entity outside if it is inside a vehicle. Otherwise, if it is embedded in a structure it collides with,
    /// backs it out the way it came in or, when that isn't known, moves it to the nearest clear floor on the side it was
    /// mostly on. Every try goes to the admin log, with what came of it.
    /// </summary>
    /// <param name="message">The player-facing result.</param>
    /// <param name="how">How it came about, for the admin log.</param>
    public bool TryUnstuck(EntityUid user, out string message, string how = "used Unstick me")
    {
        if (_vehicleInterior.TryGetVehicleFromInterior(user, out var vehicle) && vehicle is { } vehicleUid)
            return TryLeaveVehicle(user, vehicleUid, how, out message);

        var xform = Transform(user);
        if (HasComp<GhostComponent>(user) || !_physicsQuery.TryComp(user, out var body) || !body.CanCollide
            || !TryGetFrame(user, xform, out var frame))
            return Refuse(user, how, "wg-unstuck-no-body", "no solid body", out message);

        if (_container.IsEntityInContainer(user))
            return Refuse(user, how, "wg-unstuck-in-container", $"inside {ToPrettyString(xform.ParentUid)}", out message);

        if (_buckle.IsBuckled(user))
            return Refuse(user, how, "wg-unstuck-buckled", $"buckled to {ToPrettyString(xform.ParentUid)}", out message);

        if (FindSolid(frame, xform.MapID, _transform.GetWorldPosition(xform), frame.Radius - EmbedDepth) is not { } blocker)
            return Refuse(user, how, "wg-unstuck-not-stuck", $"not inside anything, {(TouchesStructure(user) ? "touching" : "not touching")} a structure", out message);

        // The grid it is stuck in, which a body out in space isn't on.
        if ((Transform(blocker).GridUid ?? xform.GridUid) is not { } gridUid
            || !_gridQuery.TryComp(gridUid, out var grid)
            || !TryBackOut((gridUid, grid), frame, xform, out var target)
            && !TryFindClearSpot((gridUid, grid), frame, xform, out target))
            return Refuse(user, how, "wg-unstuck-no-room", $"no way out of {ToPrettyString(blocker)}", out message);

        if (TryComp<PullableComponent>(user, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(user, pullable);

        if (TryComp<PullerComponent>(user, out var puller)
            && puller.Pulling is { } pulled
            && TryComp<PullableComponent>(pulled, out var pulledComp))
            _pulling.TryStopPull(pulled, pulledComp);

        var from = xform.Coordinates;
        _transform.SetMapCoordinates((user, xform), _transform.ToMapCoordinates(target));
        // Outside a ship under way, it goes along with it rather than being run down again.
        _physics.SetLinearVelocity(user, xform.GridUid == null ? _physics.GetLinearVelocity(gridUid, target.Position) : Vector2.Zero, body: body);

        // The last look may have been inside the wall, before physics noticed.
        if (TryComp<WGClearSpotComponent>(user, out var spot))
            spot.Unsure.Map = null;

        _adminLog.Add(LogType.Teleport, LogImpact.Low,
            $"{ToPrettyString(user):player} {how}, moved from {from} to {target}, out of {ToPrettyString(blocker):blocker}");

        message = Loc.GetString("wg-unstuck-done");
        return true;
    }

    /// <summary>Turns a try down, and logs why.</summary>
    private bool Refuse(EntityUid user, string how, string reason, string detail, out string message)
    {
        message = Loc.GetString(reason);
        _adminLog.Add(LogType.Teleport, LogImpact.Low,
            $"{ToPrettyString(user):player} {how} and wasn't moved from {Transform(user).Coordinates}: {detail}");
        return false;
    }

    /// <summary>
    /// Puts an occupant, living, dead or a ghost, out through the vehicle's exits, unbuckling them from their seat.
    /// A locked vehicle still holds the living, as do cuffs, stuns and being down.
    /// </summary>
    private bool TryLeaveVehicle(EntityUid user, EntityUid vehicle, string how, out string message)
    {
        var ghost = HasComp<GhostComponent>(user);
        if (!ghost && _container.IsEntityInContainer(user))
            return Refuse(user, how, "wg-unstuck-in-container", $"inside {ToPrettyString(Transform(user).ParentUid)}", out message);

        var living = !ghost && !_mobState.IsDead(user);
        if (living && TryComp<VehicleLockComponent>(vehicle, out var vehicleLock) && vehicleLock.Locked)
            return Refuse(user, how, "wg-unstuck-vehicle-locked", $"locked in {ToPrettyString(vehicle)}", out message);

        // The living get out only as they could through a door: not cuffed, stunned or down.
        // Being knocked down doesn't block interaction, so it is checked on its own.
        if (living && (!_actionBlocker.CanInteract(user, null) || HasComp<KnockedDownComponent>(user)))
            return Refuse(user, how, "wg-unstuck-vehicle-restrained", $"restrained in {ToPrettyString(vehicle)}", out message);

        if (TryComp<BuckleComponent>(user, out var buckle) && buckle.BuckledTo != null)
            _buckle.Unbuckle((user, buckle), null);

        if (!_vehicleInterior.TryExitVehicle(vehicle, user))
        {
            // A ghost needs no floor, so it can always come out on the vehicle itself.
            if (!ghost)
                return Refuse(user, how, "wg-unstuck-vehicle-blocked", $"no way out of {ToPrettyString(vehicle)}", out message);

            _transform.SetMapCoordinates(user, _transform.GetMapCoordinates(vehicle));
        }

        _adminLog.Add(LogType.Teleport, LogImpact.Low,
            $"{ToPrettyString(user):player} {how} to leave {ToPrettyString(vehicle):vehicle}, now at {Transform(user).Coordinates}");

        message = Loc.GetString("wg-unstuck-vehicle-done");
        return true;
    }

    /// <summary>
    /// Finds the first place the body fits on the straight way back to where it last wasn't stuck. It came that way, so
    /// what is in between doesn't matter, and it can't come out on the far side of a wall.
    /// </summary>
    private bool TryBackOut(Entity<MapGridComponent> grid, Frame frame, TransformComponent xform, out EntityCoordinates target)
    {
        target = default;
        if (!TryComp<WGClearSpotComponent>(frame.Uid, out var spot) || !spot.Clear.Spots.TryGetValue(grid, out var clear))
            return false;

        var local = _transform.WithEntityId(xform.Coordinates, grid).Position;
        var way = clear - local;
        var distance = way.Length();
        var reach = MathF.Min(distance, WideSearchRadius * grid.Comp.TileSize);
        var matrix = _transform.GetWorldMatrix(grid);
        for (var along = BackOutStep; along < reach + BackOutStep; along += BackOutStep)
        {
            var at = local + way / distance * MathF.Min(along, reach);
            var indices = new Vector2i((int) MathF.Floor(at.X / grid.Comp.TileSize), (int) MathF.Floor(at.Y / grid.Comp.TileSize));
            if (IsSpaceTile(grid, indices) != spot.Clear.Space
                || FindSolid(frame, xform.MapID, Vector2.Transform(at, matrix), frame.Radius - ContactSlop) != null)
                continue;

            target = new EntityCoordinates(grid, at);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Searches for clear floor, or open space for a body that was last clear out there, within <see cref="SearchRadius"/>
    /// and then <see cref="WideSearchRadius"/>. One nobody knows about may come out in space if there is no floor.
    /// </summary>
    private bool TryFindClearSpot(Entity<MapGridComponent> grid, Frame frame, TransformComponent xform, out EntityCoordinates target)
    {
        var local = _transform.WithEntityId(xform.Coordinates, grid).Position;
        var origin = new Vector2i((int) MathF.Floor(local.X / grid.Comp.TileSize), (int) MathF.Floor(local.Y / grid.Comp.TileSize));
        var map = xform.MapUid ?? grid.Owner;
        FindBarriers(xform.MapID);

        // Someone who was out in space never comes out inside, nor the other way round. Where they were on another map, before
        // a portal or a jump, says nothing.
        bool? space = TryComp<WGClearSpotComponent>(frame.Uid, out var spot) && spot.Clear.Map == map ? spot.Clear.Space : null;
        target = default;
        if (space != true
            && (TryFindNearest(grid, local, origin, frame, xform.MapID, map, SearchRadius, false, out target)
                || TryFindNearest(grid, local, origin, frame, xform.MapID, map, WideSearchRadius, false, out target)))
            return true;

        if (space == false)
            return false;

        return TryFindNearest(grid, local, origin, frame, xform.MapID, map, SearchRadius, true, out target)
            || TryFindNearest(grid, local, origin, frame, xform.MapID, map, WideSearchRadius, true, out target);
    }

    /// <summary>
    /// Picks the clear floor tile, or with <paramref name="space"/> the clear space tile, nearest the entity's exact
    /// position, so it comes out on the side it was mostly on. A tile behind another wall or outside the map's barrier
    /// doesn't count, a tile where the body would overlap a structure doesn't either, and breathable air only breaks a tie.
    /// </summary>
    private bool TryFindNearest(
        Entity<MapGridComponent> grid,
        Vector2 local,
        Vector2i origin,
        Frame frame,
        MapId mapId,
        EntityUid map,
        int radius,
        bool space,
        out EntityCoordinates target)
    {
        target = default;
        var tileSize = grid.Comp.TileSize;
        var matrix = _transform.GetWorldMatrix(grid);

        var found = false;
        var bestSafe = false;
        var bestDistance = float.MaxValue;

        for (var dx = -radius; dx <= radius; dx++)
        for (var dy = -radius; dy <= radius; dy++)
        {
            var indices = origin + new Vector2i(dx, dy);
            if (IsSpaceTile(grid, indices) != space)
                continue;

            var center = new Vector2((indices.X + 0.5f) * tileSize, (indices.Y + 0.5f) * tileSize);
            var distance = (center - local).Length();
            if (found && distance > bestDistance + TieDistance)
                continue;

            // The whole body must fit; only a contact's worth is allowed, so one exactly a corridor wide still does.
            var world = Vector2.Transform(center, matrix);
            if (BeyondBarrier(world)
                || FindSolid(frame, mapId, world, frame.Radius - ContactSlop) != null
                || BehindWall(grid, local, center, origin, indices, frame))
                continue;

            // The nearer tile wins; within a tie, breathable air wins, then the nearer.
            var safe = !space && _atmosphere.IsTileMixtureProbablySafe(grid.Owner, map, indices);
            var better = !found
                || distance < bestDistance - TieDistance
                || safe && !bestSafe
                || safe == bestSafe && distance < bestDistance;
            if (!better)
                continue;

            found = true;
            bestSafe = safe;
            bestDistance = distance;
            target = new EntityCoordinates(grid, center);
        }

        return found;
    }

    /// <summary>
    /// Whether the way from the entity to a tile crosses a wall, window or door on a tile other than the one it is stuck in;
    /// machines and furniture are passed by. Walks every tile the straight line enters, so one it only clips at a corner
    /// still counts.
    /// </summary>
    private bool BehindWall(Entity<MapGridComponent> grid, Vector2 from, Vector2 to, Vector2i origin, Vector2i target, Frame frame)
    {
        var tileSize = grid.Comp.TileSize;
        var start = from / tileSize;
        var delta = to / tileSize - start;
        var x = (int) MathF.Floor(start.X);
        var y = (int) MathF.Floor(start.Y);
        var stepX = Math.Sign(delta.X);
        var stepY = Math.Sign(delta.Y);

        // The share of the line between grid lines on each axis, and how far along it the next one is.
        var spanX = stepX != 0 ? 1f / MathF.Abs(delta.X) : float.PositiveInfinity;
        var spanY = stepY != 0 ? 1f / MathF.Abs(delta.Y) : float.PositiveInfinity;
        var nextX = stepX > 0 ? (x + 1 - start.X) * spanX : stepX < 0 ? (start.X - x) * spanX : float.PositiveInfinity;
        var nextY = stepY > 0 ? (y + 1 - start.Y) * spanY : stepY < 0 ? (start.Y - y) * spanY : float.PositiveInfinity;

        var steps = Math.Abs(target.X - x) + Math.Abs(target.Y - y);
        for (var i = 0; i < steps && (x != target.X || y != target.Y); i++)
        {
            if (MathF.Abs(nextX - nextY) < CornerEpsilon)
            {
                // Through a corner: both tiles beside it count, so a body can't slip between two that meet there.
                if (Crosses(x + stepX, y) || Crosses(x, y + stepY))
                    return true;

                x += stepX;
                y += stepY;
                nextX += spanX;
                nextY += spanY;
                i++;
            }
            else if (nextX < nextY)
            {
                x += stepX;
                nextX += spanX;
            }
            else
            {
                y += stepY;
                nextY += spanY;
            }

            if (Crosses(x, y))
                return true;
        }

        return false;

        bool Crosses(int tileX, int tileY)
        {
            var indices = new Vector2i(tileX, tileY);
            return indices != origin && indices != target && HasWall(frame, grid, indices);
        }
    }

    /// <summary>Whether the grid has no floor at the tile.</summary>
    private bool IsSpaceTile(Entity<MapGridComponent> grid, Vector2i indices)
    {
        return !_map.TryGetTileRef(grid, grid.Comp, indices, out var tile) || _turf.IsSpace(tile);
    }

    /// <summary>
    /// The static entities intersecting a world box. The map-wide lookup only searches grids whose tiles the box
    /// touches, so this also searches grids near enough for something anchored at their edge to reach into it.
    /// </summary>
    private HashSet<EntityUid> StaticIntersecting(MapId mapId, Box2Rotated bounds)
    {
        _intersecting.Clear();
        _lookup.GetEntitiesIntersecting(_map.GetMapOrInvalid(mapId), bounds, _intersecting, LookupFlags.Static);

        _nearGrids.Clear();
        _map.FindGridsIntersecting(mapId, bounds.CalcBoundingBox().Enlarged(GridOverhang), ref _nearGrids,
            approx: true, includeMap: false);
        foreach (var grid in _nearGrids)
        {
            _lookup.GetEntitiesIntersecting(grid.Owner, bounds, _intersecting, LookupFlags.Static);
        }

        return _intersecting;
    }
}
