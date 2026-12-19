using System.Linq;
using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.CodaSites;
using Content.Server._WG.Lattice;
using Content.Server._WG.Remade.Corruption;
using Content.Server.Atmos.Components;
using Content.Server.Spawners.Components;
using Content.Server.Station.Components;
using Content.Server._WG.WolfWeather;
using Content.Shared._Crescent.Vessel;
using Content.Shared._WG.FieldOfDreams;
using Content.Shared._WG.Lattice;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.SSDIndicator;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.FieldOfDreams;

/// <summary>The Field of Dreams: the wrapping honeycomb where those who break the Lighthouse's rules are held, then woken at Central.</summary>
public sealed partial class WGFieldOfDreamsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private RotateToFaceSystem _rotate = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private WGCorruptionSystem _corruption = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private WolfWeatherSystem _weather = default!;

    // The part that is walked is a whole number of cells each way (WGFieldOfDreamsSystem.Layout.cs), with a margin of
    // the same cells all round it wider than anyone can see, so the wrap never shows.
    public const int SpanX = WGFieldOfDreamsMapComponent.SpanX;
    public const int SpanY = WGFieldOfDreamsMapComponent.SpanY;
    public const int Margin = 20;

    // The Field's own floor: its 24 variants draw one repeat of the honeycomb, four tiles by six. Weather falls on it.
    private const string FloorTile = "WGDreamFloor";
    // The planets' own rain: drawn, heard and blown by WolfWeather.
    private const string Rain = "WGRainModerate";
    private const string Biome = "WGFieldOfDreamsBiomeSource";
    private const string Watcher = "WGDreamWatcher";
    private const string Door = "WGDreamDoor";
    private const string WayOut = "WGDreamExit";
    private const string ExoticMatter = "WGExoticMatter";
    private const string Music = "WGFieldOfDreamsMusic";
    private const int Watchers = 6;

    /// <summary>How long the door stands open beside someone before it takes them.</summary>
    private static readonly TimeSpan DoorTime = TimeSpan.FromSeconds(5);

    private static readonly SoundSpecifier DoorSound = new SoundPathSpecifier("/Audio/Effects/teleport_arrival.ogg");

    /// <summary>How long someone is held.</summary>
    public TimeSpan Stay = TimeSpan.FromMinutes(3);

    /// <summary>How long someone must have been there before the way out will take them.</summary>
    public TimeSpan MinStay = TimeSpan.FromSeconds(45);

    /// <summary>How near the way out someone must come.</summary>
    private const float ExitReach = 1.3f;

    private EntityUid? _exit;

    private EntityUid? _field;
    private EntityUid? _fieldMap;
    private int _seed;
    private int _whispers = -1;
    private TimeSpan _nextTick;
    private readonly List<EntityUid> _loose = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _field = null;
            _fieldMap = null;
            _exit = null;
        });
    }

    /// <summary>Whether someone is being held in the Field.</summary>
    public bool IsDreaming(EntityUid mob) => HasComp<WGDreamerComponent>(mob);

    /// <summary>The Field's grid, once it has been made.</summary>
    public EntityUid? Field => _field is { } grid && !TerminatingOrDeleted(grid) ? grid : null;

    /// <summary>The way out standing in the Field, once it has been made.</summary>
    public EntityUid? WayOutEntity => _exit is { } exit && !TerminatingOrDeleted(exit) ? exit : null;

    /// <summary>Takes someone to the Field of Dreams, to be held there for a time and then woken at Central.</summary>
    public bool Banish(EntityUid mob, TimeSpan? time = null)
    {
        if (TerminatingOrDeleted(mob) || IsDreaming(mob))
            return false;

        var field = EnsureField();
        var now = _timing.CurTime;
        // Where they stood, on the grid or the map itself, never inside whatever they were in.
        var point = _transform.GetMapCoordinates(mob);
        var from = Transform(mob).GridUid is { } grid ? _transform.ToCoordinates(grid, point) : _transform.ToCoordinates(point);

        var dreamer = AddComp<WGDreamerComponent>(mob);
        dreamer.From = from;
        dreamer.ReleaseAt = now + (time ?? Stay);
        dreamer.Came = now;
        dreamer.NextWhisper = now + TimeSpan.FromSeconds(_random.Next(12, 25));

        // Nothing comes with them that they were tied to.
        if (TryComp<BuckleComponent>(mob, out var buckle) && buckle.Buckled)
            _buckle.TryUnbuckle((mob, buckle), null, false);
        if (TryComp<PullableComponent>(mob, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(mob, pullable);
        if (TryComp<PullerComponent>(mob, out var puller) && puller.Pulling is { } pulled && TryComp<PullableComponent>(pulled, out var theirs))
            _pulling.TryStopPull(pulled, theirs);

        SpawnAttachedTo(Door, from);
        _audio.PlayPvs(DoorSound, from);
        _transform.SetCoordinates(mob, RandomSpot(field));
        if (TryComp<ActorComponent>(mob, out var actor))
            _popup.PopupEntity(Loc.GetString("wg-fielddreams-arrive"), mob, actor.PlayerSession, PopupType.Large);
        return true;
    }

    /// <summary>Wakes someone from the Field at once: at Central, or failing that where they were taken from. False if they weren't held.</summary>
    public bool Release(EntityUid mob)
    {
        if (!TryComp<WGDreamerComponent>(mob, out var dreamer))
            return false;

        KeepWhatWasTheCodas(mob);
        var to = CentralSpot() ?? (dreamer.From.IsValid(EntityManager) ? dreamer.From : (EntityCoordinates?) null);
        if (dreamer.Door is { } door)
            QueueDel(door);
        RemComp<WGDreamerComponent>(mob);
        if (to is not { } wake)
        {
            Log.Warning($"Nowhere to wake {ToPrettyString(mob)} from the Field of Dreams.");
            return true;
        }

        _transform.SetCoordinates(mob, wake);
        SpawnAttachedTo(Door, wake);
        _audio.PlayPvs(DoorSound, wake);
        if (TryComp<ActorComponent>(mob, out var actor))
            _popup.PopupEntity(Loc.GetString("wg-fielddreams-wake"), mob, actor.PlayerSession, PopupType.Large);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (Field is not { } field)
            return;

        Wrap(field);
        var now = _timing.CurTime;
        if (now < _nextTick)
            return;

        _nextTick = now + TimeSpan.FromSeconds(1);
        WrapLoose(field);
        var release = new List<EntityUid>();
        var found = false;
        var dreamers = new List<(EntityUid Uid, Vector2 At)>();
        var query = EntityQueryEnumerator<WGDreamerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var dreamer, out var xform))
        {
            // Carried off the map by an admin: they are no longer held.
            if (xform.MapUid != _fieldMap)
            {
                RemCompDeferred<WGDreamerComponent>(uid);
                continue;
            }

            dreamers.Add((uid, xform.LocalPosition));
            if (now >= dreamer.ReleaseAt)
            {
                release.Add(uid);
                continue;
            }

            TryComp<ActorComponent>(uid, out var actor);
            // They have found the way out: it takes them, if they have been here long enough to have earned it.
            if (ExitAt(field) is { } exit && Wrapped(exit - xform.LocalPosition).Length() <= ExitReach)
            {
                if (now - dreamer.Came >= MinStay)
                {
                    release.Add(uid);
                    found = true;
                    continue;
                }

                if (!dreamer.Refused && actor != null)
                {
                    dreamer.Refused = true;
                    _popup.PopupEntity(Loc.GetString("wg-fielddreams-not-yet"), uid, actor.PlayerSession, PopupType.Medium);
                }
            }

            if (dreamer.Door == null && now >= dreamer.ReleaseAt - DoorTime)
            {
                dreamer.Door = SpawnAttachedTo(Door, xform.Coordinates.Offset(new Vector2(0f, 1f)));
                _audio.PlayPvs(DoorSound, xform.Coordinates);
                if (actor != null)
                    _popup.PopupEntity(Loc.GetString("wg-fielddreams-door"), uid, actor.PlayerSession, PopupType.Large);
            }

            if (actor != null && now >= dreamer.NextWhisper && Whisper() is { } whisper)
            {
                dreamer.NextWhisper = now + TimeSpan.FromSeconds(_random.Next(22, 40));
                _popup.PopupEntity(whisper, uid, actor.PlayerSession, PopupType.Medium);
            }
        }

        foreach (var uid in release)
            Release(uid);

        // Once used, the way out is somewhere else.
        if (found && _exit is { } used && !TerminatingOrDeleted(used))
            _transform.SetCoordinates(used, RandomSpot(field));

        WatchDreamers(field, dreamers);
    }

    /// <summary>One of the things the Field says to those it holds.</summary>
    private string? Whisper()
    {
        if (_whispers < 0)
        {
            _whispers = 0;
            while (Loc.TryGetString($"wg-fielddreams-whisper-{_whispers + 1}", out _))
                _whispers++;
        }

        return _whispers == 0 ? null : Loc.GetString($"wg-fielddreams-whisper-{_random.Next(1, _whispers + 1)}");
    }

    /// <summary>
    /// Whoever walks out of the middle of the Field is set down on the far side of it, where everything looks the same:
    /// there is no edge to reach.
    /// </summary>
    private void Wrap(EntityUid field)
    {
        // Everyone there, however they came: those it holds, and anyone who walked, was carried or looked in.
        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != _fieldMap)
                continue;

            // Off the grid altogether: back onto the Field. Inside something on it: left where they are.
            if (xform.ParentUid != field)
            {
                if (xform.GridUid != field)
                    _transform.SetCoordinates(uid, RandomSpot(field));
                continue;
            }

            // The Field is always seen the same way up: its blocks are drawn with a front, and it does not turn.
            if (TryComp<InputMoverComponent>(uid, out var mover) && mover.RelativeEntity == field
                && !mover.TargetRelativeRotation.EqualsApprox(Angle.Zero))
            {
                mover.TargetRelativeRotation = Angle.Zero;
                Dirty(uid, mover);
            }

            // Whoever is being dragged goes where the one dragging them goes.
            if (TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
                continue;

            var at = xform.LocalPosition;
            var to = new Vector2(Fold(at.X, SpanX), Fold(at.Y, SpanY));
            if (to == at)
                continue;

            if (TryComp<PullerComponent>(uid, out var puller) && puller.Pulling is { } pulled
                && Transform(pulled) is { } theirs && theirs.ParentUid == field)
                _transform.SetLocalPositionNoLerp(pulled, theirs.LocalPosition + to - at, theirs);
            _transform.SetLocalPositionNoLerp(uid, to, xform);
        }
    }

    /// <summary>Whatever lies loose outside the part that is walked, thrown or dropped there, is brought round to where it can be reached.</summary>
    private void WrapLoose(EntityUid field)
    {
        _loose.Clear();
        var children = Transform(field).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            // Players are wrapped every tick, and what stands fixed in the margin is the Field's own.
            if (TryComp<PhysicsComponent>(child, out var body) && body.BodyType != BodyType.Static && !HasComp<ActorComponent>(child)
                && !(TryComp<PullableComponent>(child, out var pullable) && pullable.BeingPulled))
                _loose.Add(child);
        }

        foreach (var uid in _loose)
        {
            var xform = Transform(uid);
            var at = xform.LocalPosition;
            var to = new Vector2(Fold(at.X, SpanX), Fold(at.Y, SpanY));
            if (to != at)
                _transform.SetLocalPositionNoLerp(uid, to, xform);
        }
    }

    private static float Fold(float value, int span)
    {
        if (value < Margin)
            return value + span;
        return value >= Margin + span ? value - span : value;
    }

    /// <summary>Where the way out stands on the Field, if it does.</summary>
    private Vector2? ExitAt(EntityUid field)
    {
        if (_exit is not { } exit || TerminatingOrDeleted(exit) || Transform(exit).ParentUid != field)
            return null;

        return Transform(exit).LocalPosition;
    }

    /// <summary>The shortest way between two places on a field that wraps.</summary>
    private static Vector2 Wrapped(Vector2 offset)
    {
        return new Vector2(Shortest(offset.X, SpanX), Shortest(offset.Y, SpanY));
    }

    private static float Shortest(float value, int span)
    {
        value %= span;
        if (value > span / 2f)
            return value - span;
        return value < -span / 2f ? value + span : value;
    }

    /// <summary>
    /// Whatever of the Coda's someone is carrying stays in the Field when they leave it: exotic matter, and anything
    /// else the Coda wants back.
    /// </summary>
    private void KeepWhatWasTheCodas(EntityUid mob)
    {
        var xform = Transform(mob);
        if (xform.MapUid != _fieldMap)
            return;

        var kept = new List<EntityUid>();
        var inside = new Stack<EntityUid>();
        inside.Push(mob);
        while (inside.TryPop(out var parent))
        {
            var children = Transform(parent).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (HasComp<WGCodaLureComponent>(child) || TryComp<StackComponent>(child, out var stack) && stack.StackTypeId == ExoticMatter)
                    kept.Add(child);
                else
                    inside.Push(child);
            }
        }

        if (kept.Count == 0)
            return;

        var here = xform.Coordinates;
        foreach (var item in kept)
            _transform.SetCoordinates(item, here);
        if (TryComp<ActorComponent>(mob, out var actor))
            _popup.PopupEntity(Loc.GetString("wg-fielddreams-keeps"), mob, actor.PlayerSession, PopupType.LargeCaution);
    }

    /// <summary>
    /// The watchers look at the way out, always: follow where they look and it can be found. They are elsewhere when
    /// someone comes close.
    /// </summary>
    private void WatchDreamers(EntityUid field, List<(EntityUid Uid, Vector2 At)> dreamers)
    {
        if (dreamers.Count == 0)
            return;

        var watchers = EntityQueryEnumerator<WGDreamWatcherComponent, TransformComponent>();
        while (watchers.MoveNext(out var uid, out var watcher, out var xform))
        {
            if (xform.ParentUid != field)
                continue;

            var nearest = dreamers.MinBy(d => (d.At - xform.LocalPosition).LengthSquared());
            if ((nearest.At - xform.LocalPosition).Length() <= watcher.Shy)
            {
                // Somewhere else, a little way off, still looking.
                for (var attempt = 0; attempt < 20; attempt++)
                {
                    var tile = (nearest.At + _random.NextAngle().ToVec() * _random.NextFloat(8f, 13f)).Floored();
                    if (!Inside(tile) || !Open(tile))
                        continue;

                    _transform.SetLocalPositionNoLerp(uid, new Vector2(tile.X + 0.5f, tile.Y + 0.5f), xform);
                    break;
                }
            }

            // Towards the way out, the short way round; with none standing, at whoever is nearest.
            var towards = ExitAt(field) is { } door
                ? _transform.ToMapCoordinates(new EntityCoordinates(field, xform.LocalPosition + Wrapped(door - xform.LocalPosition))).Position
                : _transform.GetWorldPosition(nearest.Uid);
            _rotate.TryFaceCoordinates(uid, towards);
        }
    }

    // The place.

    /// <summary>The Field's grid, made if this is the first time it is needed this round.</summary>
    public EntityUid EnsureField()
    {
        if (Field is { } made)
            return made;

        _seed = _random.Next();
        var mapUid = _map.CreateMap(out var mapId);
        _meta.SetEntityName(mapUid, Loc.GetString("wg-fielddreams-name"));
        EnsureComp<WGFieldOfDreamsMapComponent>(mapUid);
        // Lit everywhere, so whoever is there can always be seen, themselves included; the stands of trees add to it.
        _map.SetAmbientLight(mapId, Color.White);
        // It is always raining there.
        _weather.SetWeather(mapUid, Rain, null);

        var gridEnt = _map.CreateGridEntity(mapId);
        var grid = gridEnt.Owner;
        _meta.SetEntityName(grid, Loc.GetString("wg-fielddreams-name"));

        var floor = _tiles[FloorTile].TileId;
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < SpanX + Margin * 2; x++)
        {
            // Each tile is the piece of the honeycomb that falls on it.
            for (var y = 0; y < SpanY + Margin * 2; y++)
                tiles.Add((new Vector2i(x, y), new Tile(floor, 0, (byte) (x % CellWide + CellWide * (y % (RowHigh * 2))))));
        }

        _map.SetTiles(grid, gridEnt.Comp, tiles);

        // It has a floor to stand on, air to breathe and music of its own, and is never tidied away for being empty.
        var gravity = EnsureComp<GravityComponent>(grid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(grid, gravity);
        EnsureComp<GridAtmosphereComponent>(grid);
        var air = EnsureComp<WGFixedAtmosphereComponent>(grid);
        air.Pressure = 101.3f;
        air.Temperature = 293.15f;
        EnsureComp<CleanupImmuneComponent>(grid);
        var music = EnsureComp<VesselMusicComponent>(grid);
        music.AmbientMusicPrototype = Music;
        Dirty(grid, music);
        // What a visitor is told on arriving: the place's name, a line under it, and that this is not uncharted space.
        var info = EnsureComp<VesselInfoComponent>(grid);
        info.Description = Loc.GetString("wg-fielddreams-arriving");
        Dirty(grid, info);
        SpawnAttachedTo(Biome, new EntityCoordinates(grid, new Vector2(Margin + SpanX / 2f, Margin + SpanY / 2f)));

        LayOut();
        var blocks = Build(grid);

        for (var i = 0; i < Watchers; i++)
        {
            var watcher = SpawnAttachedTo(Watcher, RandomSpot(grid));
            // Nobody plays it, and nothing it wears comes away.
            RemComp<SSDIndicatorComponent>(watcher);
            foreach (var item in _inventory.GetHandOrInventoryEntities(watcher))
                EnsureComp<UnremoveableComponent>(item);
        }

        _exit = SpawnAttachedTo(WayOut, RandomSpot(grid));
        _field = grid;
        _fieldMap = mapUid;
        Log.Info($"The Field of Dreams was made: {tiles.Count} tiles, {blocks} blocks.");
        return grid;
    }

    /// <summary>Whether a tile is in the part of the Field that is walked.</summary>
    private static bool Inside(Vector2i tile)
    {
        return tile.X >= Margin && tile.X < Margin + SpanX && tile.Y >= Margin && tile.Y < Margin + SpanY;
    }

    /// <summary>An open tile somewhere in the part of the Field that is walked.</summary>
    private EntityCoordinates RandomSpot(EntityUid field)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var tile = new Vector2i(Margin + _random.Next(SpanX), Margin + _random.Next(SpanY));
            if (Open(tile))
                return new EntityCoordinates(field, new Vector2(tile.X + 0.5f, tile.Y + 0.5f));
        }

        // Most of the Field is open, so this is never reached; the middle of some open cell will do.
        for (var column = 0; column < Columns; column++)
        {
            for (var row = 0; row < Rows; row++)
            {
                var cell = new Vector2i(column + Margin / CellWide, row + Margin / RowHigh + 1);
                if (!IsRaised(cell))
                    return new EntityCoordinates(field, Centre(cell) + new Vector2(0.5f, -0.5f));
            }
        }

        return new EntityCoordinates(field, new Vector2(Margin + SpanX / 2f, Margin + SpanY / 2f));
    }

    /// <summary>Somewhere to wake at Caelestinus Central: one of its arrival points, or clear floor near its middle.</summary>
    private EntityCoordinates? CentralSpot()
    {
        EntityUid? central = null;
        MapGridComponent? centralGrid = null;
        var stations = EntityQueryEnumerator<BecomesStationComponent, MapGridComponent>();
        while (stations.MoveNext(out var uid, out _, out var grid))
        {
            // The Coda's Echo is a copy of Central, and answers to its name: it is not where anyone wakes.
            if (!_corruption.IsMainStation(uid) || HasComp<WGCodaSiteGridComponent>(uid))
                continue;

            central = uid;
            centralGrid = grid;
            break;
        }

        if (central is not { } station || centralGrid == null)
            return null;

        var points = new List<EntityCoordinates>();
        var spawns = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (spawns.MoveNext(out _, out var point, out var xform))
        {
            if (xform.GridUid == station && point.SpawnType == SpawnPointType.LateJoin)
                points.Add(xform.Coordinates);
        }

        if (points.Count > 0)
            return _random.Pick(points);

        var centre = centralGrid.LocalAABB.Center.Floored();
        for (var radius = 0; radius <= 12; radius++)
        {
            for (var x = -radius; x <= radius; x++)
            {
                for (var y = -radius; y <= radius; y++)
                {
                    var tile = centre + new Vector2i(x, y);
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != radius
                        || _map.GetTileRef(station, centralGrid, tile).Tile.IsEmpty
                        || _turf.IsTileBlocked(station, tile, CollisionGroup.MobMask, centralGrid))
                        continue;

                    return _map.GridTileToLocal(station, centralGrid, tile);
                }
            }
        }

        return null;
    }
}
