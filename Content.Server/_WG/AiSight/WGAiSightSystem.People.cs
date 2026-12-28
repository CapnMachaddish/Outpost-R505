using System.Numerics;
using Content.Shared._WG.AiSight;
using Content.Shared.Eye;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationAi;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.AiSight;

/// <summary>
/// People no camera shows get a visibility layer of their own, <see cref="WGAiSightLayer.Unseen"/>. Every player's eye takes
/// that layer but that of an AI looking round, so the server never sends the AI's client the person, their name, their looks
/// or anything they carry. What it gets is a number and a place (<see cref="WGAiShape"/>).
/// </summary>
public sealed partial class WGAiSightSystem
{
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private VisibilitySystem _visibility = default!;

    /// <summary>How far from the AI's eye people are sent as shapes, in tiles. The widest screen shows about 60 to each side.</summary>
    private const float ShapeReach = 40f;

    /// <summary>Below this mass, in kilograms, a shape is drawn small: a mouse, not a person.</summary>
    private const float SmallMass = 10f;

    /// <summary>AIs whose eye doesn't take the layer.</summary>
    private readonly HashSet<EntityUid> _blind = new();

    /// <summary>People who carry the layer now.</summary>
    private readonly HashSet<EntityUid> _unseen = new();

    /// <summary>People who were still being made as they came aboard, for the next tick.</summary>
    private readonly List<EntityUid> _arrived = new();

    private readonly List<(EntityUid Person, Vector2 Place, bool Small)> _shapes = new();
    private readonly HashSet<EntityUid> _near = new();

    private void InitializePeople()
    {
        SubscribeLocalEvent<GetVisMaskEvent>(OnGetVisMask);
        SubscribeLocalEvent<MobStateComponent, EntParentChangedMessage>(OnMobMoved);
    }

    /// <summary>Whether an entity is kept from any AI, as itself or on somebody who is.</summary>
    public bool IsUnseen(EntityUid uid)
    {
        return _unseen.Count + _far.Count > 0
            && TryComp(uid, out MetaDataComponent? meta)
            && (meta.VisibilityMask & WGAiSightLayer.All) != 0;
    }

    /// <summary>Whether an entity is kept from one viewer. Never for anyone but an AI in its core.</summary>
    public bool IsKeptFrom(EntityUid viewer, EntityUid uid)
    {
        var kept = WGAiSightLayer.All & ~LayersOf(viewer);
        return kept != 0 && TryComp(uid, out MetaDataComponent? meta) && (meta.VisibilityMask & kept) != 0;
    }

    /// <summary>The layers of this system a viewer's eye takes.</summary>
    private int LayersOf(EntityUid viewer)
    {
        return (_blind.Contains(viewer) ? 0 : WGAiSightLayer.Unseen) | (_loose.Contains(viewer) ? 0 : WGAiSightLayer.Far);
    }

    /// <summary>Whether a camera shows somebody aboard, from the kept picture. Null on a ship without an AI looking round.</summary>
    public bool? IsShown(EntityUid person)
    {
        var xform = Transform(person);
        return xform.GridUid is { } grid && _ships.TryGetValue(grid, out var ship) && ship.Ready && TryComp<MapGridComponent>(grid, out var map)
            ? ship.Map.IsFull(_map.LocalToTile(grid, map, xform.Coordinates))
            : null;
    }

    /// <summary>Whether an AI's own cameras show the place of something, on any ship. True for an AI without a picture of its ship.</summary>
    public bool ShowsPlace(EntityUid ai, EntityUid thing)
    {
        if (Transform(ai).GridUid is not { } grid || !_ships.TryGetValue(grid, out var ship) || !TryComp<MapGridComponent>(grid, out var map))
            return true;

        return ship.Ready
            && Transform(thing).MapID == Transform(grid).MapID
            && ship.Map.IsFull(_map.WorldToLocal(grid, map, _transform.GetWorldPosition(thing)).Floored());
    }

    /// <summary>Whether an AI is kept from seeing people no camera shows.</summary>
    public bool IsBlind(EntityUid viewer) => _blind.Contains(viewer);

    /// <summary>Takes out of a filter the AIs that mustn't read something said of an entity, as it can name them.</summary>
    public Filter WithoutBlind(EntityUid uid, Filter filter)
    {
        return IsUnseen(uid) ? filter.Clone().RemoveWhereAttachedEntity(viewer => IsKeptFrom(viewer, uid)) : filter;
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<StationAiHeldComponent>(args.Entity))
            WakeNow();

        RefreshEye(args.Entity);
    }

    private void OnGetVisMask(ref GetVisMaskEvent args)
    {
        args.VisibilityMask |= LayersOf(args.Entity);
    }

    private void RefreshEye(EntityUid viewer)
    {
        if (!TerminatingOrDeleted(viewer) && TryComp<EyeComponent>(viewer, out var eye))
            _eye.SetVisibilityMask(viewer, WGAiSightLayer.Without(eye.VisibilityMask) | LayersOf(viewer), eye);
    }

    private void Blind(EntityUid ai)
    {
        _blind.Add(ai);
        RefreshEye(ai);
        StandInAll(ai);
    }

    private void Unblind(EntityUid ai)
    {
        if (_blind.Remove(ai))
            RefreshEye(ai);
    }

    /// <summary>Whether a mob can be somebody to hide: not an AI or its eye, and not a ghost or something else out of sight already.</summary>
    private bool IsSomebody(EntityUid uid)
    {
        return !HasComp<StationAiHeldComponent>(uid)
            && (!TryComp<VisibilityComponent>(uid, out var visibility) || (visibility.Layer & (int) VisibilityFlags.Normal) != 0);
    }

    /// <summary>Hides somebody who comes aboard at once, rather than at the next look, and lets go of somebody who leaves.</summary>
    private void OnMobMoved(Entity<MobStateComponent> ent, ref EntParentChangedMessage args)
    {
        // Somebody who appears round a loose core is looked at in the next tick.
        if (_loose.Count > 0 && IsRoundLooseCore(_transform.GetMapCoordinates(args.Transform)))
            _nextLoose = TimeSpan.Zero;

        if (!_eyesOn || _ships.Count == 0 && _unseen.Count == 0)
            return;

        if (TerminatingOrDeleted(ent))
        {
            _unseen.Remove(ent);
            return;
        }

        if (args.Transform.GridUid is not { } grid || !_ships.TryGetValue(grid, out var ship))
        {
            Show(ent);
            return;
        }

        if (!IsSomebody(ent))
            return;

        ship.People.Add(ent);

        if (LifeStage(ent) < EntityLifeStage.MapInitialized)
            _arrived.Add(ent);
        else if (TryComp<MapGridComponent>(grid, out var map))
            Hide(ship, map, ent, args.Transform);
    }

    /// <summary>Hides whoever was made aboard since the last tick, such as somebody out of cryo.</summary>
    private void HideArrived()
    {
        foreach (var person in _arrived)
        {
            if (!TerminatingOrDeleted(person)
                && Transform(person) is { GridUid: { } grid } xform
                && _ships.TryGetValue(grid, out var ship)
                && TryComp<MapGridComponent>(grid, out var map))
                Hide(ship, map, person, xform);
        }

        _arrived.Clear();
    }

    private void FindPeople()
    {
        if (!_eyesOn)
            return;

        var query = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is { } grid && _ships.TryGetValue(grid, out var ship) && IsSomebody(uid))
                ship.People.Add(uid);
        }
    }

    /// <summary>Gives somebody the layer, or takes it off them, by whether a camera shows their tile. Returns whether one does. None does on a ship still being worked out.</summary>
    private bool Hide(ShipSight ship, MapGridComponent grid, EntityUid person, TransformComponent xform)
    {
        var shown = ship.Ready && ship.Map.IsFull(_map.LocalToTile(ship.Ship, grid, xform.Coordinates));
        if (shown)
            Show(person);
        else if (_unseen.Add(person))
            _visibility.AddLayer(person, (ushort) WGAiSightLayer.Unseen);

        return shown;
    }

    private void Show(EntityUid person)
    {
        if (_unseen.Remove(person) && !TerminatingOrDeleted(person))
            _visibility.RemoveLayer(person, (ushort) WGAiSightLayer.Unseen);
    }

    private void ShowEveryone(ShipSight ship)
    {
        foreach (var person in ship.People)
        {
            Show(person);
        }

        ship.People.Clear();
    }

    /// <summary>Hides everyone aboard no camera shows, and notes where machines see one of them.</summary>
    private void LookAtPeople(ShipSight ship, MapGridComponent grid)
    {
        _shapes.Clear();
        if (!_eyesOn)
            return;

        ship.People.RemoveWhere(person => !LookAt(ship, grid, person));
    }

    /// <summary>False for somebody who isn't aboard any more.</summary>
    private bool LookAt(ShipSight ship, MapGridComponent grid, EntityUid person)
    {
        if (TerminatingOrDeleted(person))
        {
            _unseen.Remove(person);
            return false;
        }

        var xform = Transform(person);
        if (xform.GridUid != ship.Ship)
        {
            // They may be on another ship with an AI, which hides them itself.
            if (xform.GridUid is not { } other || !_ships.ContainsKey(other))
                Show(person);
            return false;
        }

        if (Hide(ship, grid, person, xform))
            return true;

        if (!ship.Map.IsShape(_map.LocalToTile(ship.Ship, grid, xform.Coordinates)) || _alarms.IsHidden(person))
            return true;

        var place = xform.ParentUid == ship.Ship
            ? xform.LocalPosition
            : _transform.WithEntityId(xform.Coordinates, ship.Ship).Position;
        _shapes.Add((person, place, TryComp<PhysicsComponent>(person, out var body) && body.FixturesMass < SmallMass));
        return true;
    }

    /// <summary>
    /// Tells an AI of the shapes round its eye that moved, came or went. Their numbers count up as they come into sight, so
    /// one that was out of sight for a moment comes back as somebody else.
    /// </summary>
    private void AddShapes(ShipSight ship, EntityUid ai, Viewer viewer, WGAiSightEvent news)
    {
        _near.Clear();
        if (_shapes.Count > 0 && TryGetView(ship, ai, out var view))
        {
            foreach (var (person, place, small) in _shapes)
            {
                if ((place - view).LengthSquared() > ShapeReach * ShapeReach)
                    continue;

                _near.Add(person);
                var known = viewer.Shapes.TryGetValue(person, out var before);
                var shape = new WGAiShape(known ? before.Id : viewer.NextShape++, WGAiSightUnits.Pack(place.X), WGAiSightUnits.Pack(place.Y), small);
                if (known && shape == before)
                    continue;

                viewer.Shapes[person] = shape;
                news.Shapes.Add(shape);
            }
        }

        if (viewer.Shapes.Count == _near.Count)
            return;

        foreach (var person in new List<EntityUid>(viewer.Shapes.Keys))
        {
            if (!_near.Contains(person) && viewer.Shapes.Remove(person, out var gone))
                news.GoneShapes.Add(gone.Id);
        }
    }

    /// <summary>Where on its ship an AI looks.</summary>
    private bool TryGetView(ShipSight ship, EntityUid ai, out Vector2 view)
    {
        view = default;
        if (TerminatingOrDeleted(ai) || !_stationAi.TryGetCore(ai, out var core) || core.Comp?.RemoteEntity is not { } eye || TerminatingOrDeleted(eye))
            return false;

        var at = _transform.GetMapCoordinates(eye);
        if (at.MapId != Transform(ship.Ship).MapID)
            return false;

        view = Vector2.Transform(at.Position, _transform.GetInvWorldMatrix(ship.Ship));
        return true;
    }

    /// <summary>Searches the world once for what sees like a camera aboard the ships with an AI awake.</summary>
    private void FindCameras()
    {
        var query = EntityQueryEnumerator<StationAiVisionComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is { } grid && _ships.TryGetValue(grid, out var ship) && ship.Cameras.Add(uid)
                && TryComp<MapGridComponent>(grid, out var map))
                CheckCamera(ship, map, uid);
        }
    }

    /// <summary>Follows cameras that move, such as a cyborg's, and shuts the ones that went out.</summary>
    private void CheckCameras(ShipSight ship, MapGridComponent grid)
    {
        AddFeeds(ship);
        ship.Cameras.RemoveWhere(camera => !CheckCamera(ship, grid, camera));
    }

    /// <summary>Takes in a camera the moment it is there, such as the hologram an AI has just put on a holopad.</summary>
    private void OnCameraStartup(Entity<StationAiVisionComponent> ent, ref ComponentStartup args)
    {
        if (_ships.Count == 0
            || Transform(ent).GridUid is not { } grid
            || !_ships.TryGetValue(grid, out var ship)
            || !TryComp<MapGridComponent>(grid, out var map))
            return;

        ship.Cameras.Add(ent);
        CheckCamera(ship, map, ent);
        ship.NextLook = TimeSpan.Zero;
    }

    /// <summary>False for a camera that isn't aboard any more.</summary>
    private bool CheckCamera(ShipSight ship, MapGridComponent grid, EntityUid camera)
    {
        if (TerminatingOrDeleted(camera)
            || Transform(camera) is not { } xform
            || xform.GridUid != ship.Ship)
        {
            ship.Map.RemoveEye(camera);
            return false;
        }

        if (IsWatched(camera))
        {
            ship.Map.SetEye(camera, _map.LocalToTile(ship.Ship, grid, xform.Coordinates), FeedRange, Vector2i.Zero, true);
            return true;
        }

        if (!TryComp<StationAiVisionComponent>(camera, out var vision))
        {
            ship.Map.RemoveEye(camera);
            return false;
        }

        if (vision.Enabled)
            ship.Map.SetEye(camera, _map.LocalToTile(ship.Ship, grid, xform.Coordinates), vision.Range, Vector2i.Zero, true, vision.Occluded);
        else
            ship.Map.RemoveEye(camera);

        return true;
    }
}
