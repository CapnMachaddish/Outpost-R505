using System.Linq;
using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server._NF.Shuttles.Components;
using Content.Server._WG.MappingTools;
using Content.Server.Parallax;
using Content.Server.Chat.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Liquids;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Liquids;

public sealed partial class WGFloodSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private CEZLevelsSystem _levels = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MappingProtectionSystem _protection = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    /// <summary>Flood steps a sunk hull stays dry before it rises, the same wait as for sinking.</summary>
    private const int RefloatSteps = 6;

    /// <summary>The share of deck the sea may still reach in a rising hull; at half flooded it would sink again.</summary>
    private const float RefloatOpenDeck = 0.4f;

    private readonly HashSet<EntityUid> _contacts = new();
    private readonly HashSet<EntityUid> _occupants = new();
    private List<Entity<MapGridComponent>> _nearby = new();

    private void InitializeHullContact()
    {
        SubscribeLocalEvent<MapGridComponent, MapInitEvent>(OnHullInit);
        SubscribeLocalEvent<ShuttleComponent, MoveEvent>(OnHullMoved);
    }

    private bool IsBelow(EntityUid uid) =>
        TryComp<WGOceanLayerComponent>(Transform(uid).MapUid, out var sea) && sea.Submerged;

    private void OnHullInit(Entity<MapGridComponent> ent, ref MapInitEvent args)
    {
        if (!HasComp<MapComponent>(ent) && HasComp<WGOceanLayerComponent>(Transform(ent).MapUid))
            _contacts.Add(ent.Owner);
    }

    private void OnHullMoved(Entity<ShuttleComponent> ent, ref MoveEvent args)
    {
        if (HasComp<WGOceanLayerComponent>(args.NewPosition.EntityId) ||
            HasComp<WGOceanLayerComponent>(args.OldPosition.EntityId))
            _contacts.Add(ent.Owner);
    }

    /// <summary>Coalesce movement until the next water step. Settled ships cost no polling.</summary>
    private void CheckContacts()
    {
        if (_contacts.Count == 0)
            return;

        _work.Clear();
        _work.AddRange(_contacts);
        foreach (var uid in _work)
        {
            _contacts.Remove(uid);
            if (TerminatingOrDeleted(uid) || !TryComp<MapGridComponent>(uid, out var grid) || HasComp<MapComponent>(uid))
                continue;

            var below = IsBelow(uid);
            if (below && HasComp<ForceAnchorComponent>(uid))
                Anchor(uid);
            var afloat = !below && CanFloat(uid) && OverWater((uid, grid));
            if (!TryComp<WGFloodComponent>(uid, out var state))
            {
                if (!afloat && !below)
                    continue;
                state = EnsureComp<WGFloodComponent>(uid);
            }
            else if (state.Afloat == afloat && !below)
                continue;

            state.Afloat = afloat;
            state.OverloadedSteps = 0;
            Wake(uid);
            if (afloat)
                Splash((uid, grid));
        }
    }

    /// <summary>A ship that sinks after map initialization also needs its body locked immediately.</summary>
    private void Anchor(EntityUid uid)
    {
        EnsureComp<ForceAnchorComponent>(uid);
        EnsureComp<PreventGridAnchorChangesComponent>(uid);
        _shuttle.Disable(uid, force: true);
    }

    private bool CanFloat(EntityUid uid) =>
        TryComp<PhysicsComponent>(uid, out var body) && body.BodyType == BodyType.Dynamic &&
        !HasComp<ForceAnchorComponent>(uid) && !HasComp<CEZMappingAnchorGridComponent>(uid) &&
        !HasComp<WGBuoyantComponent>(uid);

    private Vector2i TileBelow(Entity<MapGridComponent> layer, Matrix3x2 matrix, float tileSize, Vector2i cell)
    {
        var centre = ((Vector2) cell + new Vector2(0.5f)) * tileSize;
        return _map.WorldToTile(layer, layer.Comp, Vector2.Transform(centre, matrix));
    }

    /// <summary>Sample the first breach once per fill, even for a base beneath a streamed-out surface.</summary>
    private void SampleSource(Entity<MapGridComponent> hull, WGFloodComponent state, Vector2i cell)
    {
        state.Reagent = "Water";
        state.Tint = FloodTint;
        if (Transform(hull).MapUid is not { } map || !TryComp<WGOceanLayerComponent>(map, out var sea))
            return;
        var source = sea.Submerged ? sea.Other : map;
        if (!TryComp<MapGridComponent>(source, out var grid))
            return;
        var at = TileBelow((source, grid), _transform.GetWorldMatrix(hull), hull.Comp.TileSize, cell);
        if (!_map.TryGetTile(grid, at, out var tile) || tile.IsEmpty)
        {
            if (!TryComp<BiomeComponent>(source, out var biome) ||
                !_biome.TryGetBiomeTile(at, biome.Layers, biome.Seed, (Entity<MapGridComponent>?) null, out var natural))
                return;
            tile = natural.Value;
        }

        var def = _turf.GetContentTileDefinition(tile);
        if (def.WGLiquidDepth <= 0 || def.Reagent is not { } reagent || reagent.Id == "Water")
            return;
        state.Reagent = reagent.Id;
        state.Tint = def.WGWaterColor;
    }

    /// <summary>Probe at most eight rows and columns per move. A grounded quarter of the deck supports the ship.</summary>
    private bool OverWater(Entity<MapGridComponent> hull)
    {
        if (Transform(hull).MapUid is not { } map || !HasComp<WGOceanLayerComponent>(map) ||
            !TryComp<MapGridComponent>(map, out var surface))
            return false;

        var matrix = _transform.GetWorldMatrix(hull);
        var bounds = hull.Comp.LocalAABB;
        var size = hull.Comp.TileSize;
        var columns = Math.Clamp((int) MathF.Round(bounds.Width / size), 1, 8);
        var rows = Math.Clamp((int) MathF.Round(bounds.Height / size), 1, 8);
        var supported = 0;
        var count = 0;
        for (var y = 0; y < rows; y++)
        for (var x = 0; x < columns; x++)
        {
            var point = bounds.BottomLeft + new Vector2((x + 0.5f) * bounds.Width / columns,
                (y + 0.5f) * bounds.Height / rows);
            var cell = (point / size).Floored();
            if (!_map.TryGetTile(hull.Comp, cell, out var deck) || deck.IsEmpty)
                continue;
            count++;
            var at = TileBelow((map, surface), matrix, size, cell);
            if (_liquids.SeabedViewDepth((map, surface), at) < WGSwimming.MinimumDepth)
                supported++;
            if (supported * 4 >= columns * rows)
                return false;
        }

        // Thin or irregular hulls may fall between samples.
        return count == 0 ? DepthUnder(hull) >= WGSwimming.MinimumDepth : supported * 4 < count;
    }

    /// <summary>Impacts and final descent still check every hull tile for support.</summary>
    public float DepthUnder(Entity<MapGridComponent> hull)
    {
        if (Transform(hull).MapUid is not { } map || !TryComp<WGOceanLayerComponent>(map, out var layer) ||
            layer.Submerged || !TryComp<MapGridComponent>(map, out var surface))
            return 0f;

        var matrix = _transform.GetWorldMatrix(hull);
        var depth = float.MaxValue;
        foreach (var tile in _map.GetAllTiles(hull, hull.Comp))
        {
            if (tile.Tile.IsEmpty)
                continue;
            var at = TileBelow((map, surface), matrix, hull.Comp.TileSize, tile.GridIndices);
            depth = Math.Min(depth, _liquids.SeabedViewDepth((map, surface), at));
            if (depth <= 0f)
                return 0f;
        }
        return depth == float.MaxValue ? 0f : depth;
    }

    /// <summary>Reduce vertical impact by up to 30% in a trench. A grounded bow still takes the full hit.</summary>
    public float WaterImpact(Entity<MapGridComponent> hull, float impact) =>
        impact * (1f - 0.30f * Math.Clamp(DepthUnder(hull) / 8f, 0f, 1f));

    private void Splash(Entity<MapGridComponent> hull)
    {
        if (Transform(hull).MapUid is not { } map)
            return;
        var box = _transform.GetWorldMatrix(hull).TransformBox(hull.Comp.LocalAABB);
        RaiseNetworkEvent(new WGSplashdownEvent
        {
            Map = GetNetEntity(map),
            Centre = box.Center,
            Radius = Math.Clamp(Math.Max(box.Width, box.Height) * 0.5f, 1f, 12f),
        }, Filter.Pvs(hull.Owner));
    }

    /// <summary>Send one local splash per flooding hull per second, even for large breaches.</summary>
    private void SprayBreach(Entity<MapGridComponent> hull, WGFloodComponent state, Vector2i cell)
    {
        state.NextSpray = _time.CurTime + TimeSpan.FromSeconds(1);
        var coord = _map.GridTileToLocal(hull, hull.Comp, cell);
        var inward = hull.Comp.LocalAABB.Center - coord.Position;
        if (inward.LengthSquared() > 0)
            inward = Vector2.Normalize(inward);
        RaiseNetworkEvent(new WGSplashEvent
        {
            Grid = GetNetEntity(hull.Owner),
            Origin = coord.Position,
            Ends = new[] { coord.Position + inward * 0.7f },
            Tint = state.Tint,
        }, Filter.Pvs(coord));
    }

    private void WarnCrew(EntityUid hull, WGFloodComponent state)
    {
        var ratio = state.Afloat && state.Deck.Count > 0 ? state.Flooded / state.Deck.Count : 0f;
        var stage = ratio switch { >= 0.5f => 5, >= 0.4f => 4, >= 0.25f => 3, >= 0.1f => 2, > 0f => 1, _ => 0 };
        if (stage <= state.AlarmStage)
        {
            state.AlarmStage = stage;
            return;
        }
        if (_time.CurTime < state.NextAlarm && stage < 5)
            return;
        state.NextAlarm = _time.CurTime + TimeSpan.FromSeconds(4);
        state.AlarmStage = stage;
        var crew = Filter.Empty().AddWhere(session => session.AttachedEntity is { } uid && Transform(uid).GridUid == hull);
        if (!crew.Recipients.Any())
            return;
        var message = Loc.GetString(stage == 5 ? "wg-hull-sinking" : stage >= 3 ? "wg-hull-danger" : "wg-hull-leak",
            ("percent", (int) MathF.Ceiling(ratio * 100)));
        _chat.DispatchFilteredAnnouncement(crew, message, hull, Loc.GetString("wg-hull-monitor"), playSound: false);
        _audio.PlayGlobal(new SoundPathSpecifier("/Audio/Machines/vessel_warning.ogg"), crew, true,
            AudioParams.Default.WithVolume(stage >= 4 ? -4f : -9f));
    }

    /// <summary>Try to sink every six consecutive half-second steps at or above half capacity.</summary>
    private bool CheckBuoyancy(Entity<MapGridComponent> hull, WGFloodComponent state)
    {
        WarnCrew(hull, state);
        if (!state.Afloat || state.Deck.Count == 0 || state.Flooded * 2f < state.Deck.Count)
        {
            state.OverloadedSteps = 0;
            return false;
        }
        if (++state.OverloadedSteps < 6)
            return true;

        if (!CanFloat(hull) ||
            !TryComp<WGOceanLayerComponent>(Transform(hull).MapUid, out var sea))
        {
            _contacts.Add(hull.Owner);
            return false;
        }

        if (!_levels.WgCanSinkHull(hull.Owner) || DepthUnder(hull) < WGSwimming.MinimumDepth ||
            !ClearBelow(hull, sea.Other) || !_levels.WgSinkHull(hull.Owner, sea.Other))
        {
            state.OverloadedSteps = 0;
            return true;
        }

        state.Afloat = false;
        Anchor(hull.Owner);
        EnsureComp<WGSunkHullComponent>(hull.Owner);
        Wake(hull.Owner);
        return true;
    }

    /// <summary>
    /// A hull that sank this round rises once every compartment the sea can't reach is dry. Returns true while the hull
    /// has to stay in the flood step.
    /// </summary>
    private bool CheckRefloat(Entity<MapGridComponent> hull, WGFloodComponent state)
    {
        if (!TryComp<WGSunkHullComponent>(hull, out var sunk) || !IsBelow(hull.Owner))
            return false;

        // A mostly open deck would only sink again, and until the search ends a compartment may not be sealed at all.
        if (state.Deck.Count == 0 || state.Supply.Count >= state.Deck.Count * RefloatOpenDeck || Searching(state) ||
            !SealedDry(state))
        {
            sunk.DrySteps = 0;
            sunk.Told = null;
            return true;
        }

        if (++sunk.DrySteps < RefloatSteps)
            return true;
        sunk.DrySteps = 0;

        if (Rise(hull) is { } held)
        {
            if (sunk.Told != held)
                TellCrew(hull.Owner, held);
            sunk.Told = held;
            return true;
        }

        RemComp<WGSunkHullComponent>(hull.Owner);
        RemComp<ForceAnchorComponent>(hull.Owner);
        RemComp<PreventGridAnchorChangesComponent>(hull.Owner);
        _shuttle.Enable(hull.Owner, force: true);
        _contacts.Add(hull.Owner);
        TellCrew(hull.Owner, "wg-hull-refloat");
        return false;
    }

    /// <summary>Moves a dry hull up to the sea over it, or names the line that tells the crew what holds it down.</summary>
    private string? Rise(Entity<MapGridComponent> hull)
    {
        if (!_levels.WgCanSinkHull(hull.Owner))
            return "wg-hull-refloat-docked";

        if (!TryComp<WGOceanLayerComponent>(Transform(hull).MapUid, out var sea) || !ClearAbove(hull, sea.Other) ||
            !_levels.WgRefloatHull(hull.Owner, sea.Other))
            return "wg-hull-refloat-blocked";

        return null;
    }

    /// <summary>Whether the flood front has deck still to find, next to a cell it has not spread from yet.</summary>
    private static bool Searching(WGFloodComponent state)
    {
        foreach (var at in state.Frontier)
        {
            // A cell that has lost its supply is dropped without spreading.
            if (!state.Supply.ContainsKey(at))
                continue;

            foreach (var dir in Sides)
            {
                if (state.Deck.Contains(at + dir) && !state.Supply.ContainsKey(at + dir))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether all the water left is where the sea can reach, so no pump could keep it out.</summary>
    private static bool SealedDry(WGFloodComponent state)
    {
        foreach (var at in state.Water.Keys)
        {
            if (!state.Supply.ContainsKey(at))
                return false;
        }

        return true;
    }

    /// <summary>One line from the bilge monitor to whoever is aboard.</summary>
    private void TellCrew(EntityUid hull, string message)
    {
        var crew = Filter.Empty().AddWhere(session => session.AttachedEntity is { } uid && Transform(uid).GridUid == hull);
        if (!crew.Recipients.Any())
            return;

        // The ship is the source: its own alarm needs no working comms on the planet.
        _chat.DispatchFilteredAnnouncement(crew, Loc.GetString(message), hull, Loc.GetString("wg-hull-monitor"),
            playSound: false);
    }

    /// <summary>Starts a sunk hull's dry count over: a flood step that stops early never looks for water.</summary>
    private void RestartDryCount(EntityUid hull)
    {
        if (TryComp<WGSunkHullComponent>(hull, out var sunk))
            sunk.DrySteps = 0;
    }

    /// <summary>Deep water over every tile of a rising hull, and no grid, living player or obstacle in its way.</summary>
    private bool ClearAbove(Entity<MapGridComponent> hull, EntityUid target)
    {
        if (!TryComp<MapGridComponent>(target, out var surface) || !TryComp<BiomeComponent>(target, out var biome))
            return false;

        var matrix = _transform.GetWorldMatrix(hull);
        var box = matrix.TransformBox(hull.Comp.LocalAABB);
        var mapId = Transform(target).MapID;
        _nearby.Clear();
        _map.FindGridsIntersecting(mapId, box, ref _nearby, approx: false, includeMap: false);
        foreach (var grid in _nearby)
        {
            if (Overlaps(hull, matrix, grid))
                return false;
        }

        _occupants.Clear();
        _lookup.GetEntitiesIntersecting(mapId, box, _occupants, LookupFlags.Dynamic | LookupFlags.Uncontained);
        foreach (var uid in _occupants)
        {
            // Fish and bodies don't hold a wreck down; a living player in the way does.
            if (TryComp<MobStateComponent>(uid, out var mob) && !_mobState.IsDead(uid, mob) &&
                _protection.IsProtectedSelf(uid) && OverDeck(hull, uid))
                return false;
        }

        foreach (var tile in _map.GetAllTiles(hull, hull.Comp))
        {
            if (tile.Tile.IsEmpty)
                continue;
            var at = TileBelow((target, surface), matrix, hull.Comp.TileSize, tile.GridIndices);
            if (!_map.TryGetTile(surface, at, out var water) || water.IsEmpty)
            {
                // The sea over a wreck is seldom loaded, so read what the biome would put there.
                if (!_biome.TryGetBiomeTile(at, biome.Layers, biome.Seed, (Entity<MapGridComponent>?) null, out var natural))
                    return false;
                water = natural.Value;
            }

            var def = _turf.GetContentTileDefinition(water);
            if (def.WGSeabedTile == null || def.WGLiquidDepth < WGSwimming.MinimumDepth)
                return false;
        }

        return !_levels.WgObstacleUnder(hull.Owner, target);
    }

    /// <summary>Whether a tile of a grid on another layer lies over or under one of the hull's own tiles.</summary>
    private bool Overlaps(Entity<MapGridComponent> hull, Matrix3x2 matrix, Entity<MapGridComponent> other)
    {
        var angle = _transform.GetWorldRotation(hull);
        // Just short of a tile, so grids that only touch don't overlap.
        var size = new Vector2(hull.Comp.TileSize * 0.98f);
        foreach (var tile in _map.GetAllTiles(hull, hull.Comp))
        {
            var centre = Vector2.Transform(((Vector2) tile.GridIndices + new Vector2(0.5f)) * hull.Comp.TileSize, matrix);
            var tiles = _map.GetTilesIntersecting(other, other.Comp,
                new Box2Rotated(Box2.CenteredAround(centre, size), angle, centre));
            if (tiles.MoveNext(out _))
                return true;
        }

        return false;
    }

    /// <summary>Whether someone on another layer is over or under one of the hull's own tiles.</summary>
    private bool OverDeck(Entity<MapGridComponent> hull, EntityUid uid)
    {
        var tiles = _map.GetTilesIntersecting(hull, hull.Comp,
            Box2.CenteredAround(_transform.GetWorldPosition(uid), new Vector2(0.7f)));
        return tiles.MoveNext(out _);
    }

    /// <summary>Keep occupied grids, divers and solid terrain clear of the entire landing.</summary>
    private bool ClearBelow(Entity<MapGridComponent> hull, EntityUid target)
    {
        if (!TryComp<MapGridComponent>(target, out var bed) || !TryComp<BiomeComponent>(target, out var biome))
            return false;

        var matrix = _transform.GetWorldMatrix(hull);
        var box = matrix.TransformBox(hull.Comp.LocalAABB);
        var mapId = Transform(target).MapID;
        _nearby.Clear();
        _map.FindGridsIntersecting(mapId, box, ref _nearby, approx: false, includeMap: false);
        if (_nearby.Count != 0)
            return false;
        _occupants.Clear();
        _lookup.GetEntitiesIntersecting(mapId, box, _occupants, LookupFlags.Dynamic | LookupFlags.Uncontained);
        foreach (var uid in _occupants)
        {
            if (HasComp<MobStateComponent>(uid))
                return false;
        }

        foreach (var tile in _map.GetAllTiles(hull, hull.Comp))
        {
            if (tile.Tile.IsEmpty)
                continue;
            var at = TileBelow((target, bed), matrix, hull.Comp.TileSize, tile.GridIndices);
            if (!_map.TryGetTile(bed, at, out var floor) || floor.IsEmpty)
                _biome.WgLoadSeabedTile((target, biome, bed), at);
            if (!_map.TryGetTile(bed, at, out floor) || floor.IsEmpty ||
                _turf.GetContentTileDefinition(floor).WGBedDepth < WGSwimming.MinimumDepth)
                return false;
        }
        return !_levels.WgObstacleUnder(hull.Owner, target);
    }
}
