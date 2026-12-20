using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Robust.Shared.Map;
using Content.Server.Shuttles.Components;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.PlanetPois;
using Content.Shared._WG.Planets;
using Content.Shared.Gravity;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Utility;

namespace Content.Server._WG.Liquids;

public sealed partial class WGOceanSystem
{
    private const string Outpost = "/Maps/_WG/PlanetComms/comms_outpost.yml";
    [Dependency] private WGPlanetPoiSystem _pois = default!;
    [Dependency] private WGFloodSystem _flood = default!;
    [Dependency] private WGPlanetFaunaSystem _fauna = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    /// <summary>Load only the selected encounter chunk and honour later terrain edits.</summary>
    private bool PrepareHabitat(EntityCoordinates spot)
    {
        if (!TryComp<BiomeComponent>(spot.EntityId, out var biome) ||
            !TryComp<MapGridComponent>(spot.EntityId, out var grid))
            return false;
        var cell = spot.Position.Floored();
        if (!_map.TryGetTile(grid, cell, out var tile) || tile.IsEmpty)
        {
            _biome.WgLoadSeabedTile((spot.EntityId, biome, grid), cell);
            if (!_map.TryGetTile(grid, cell, out tile) || tile.IsEmpty)
                return false;
        }
        var def = _turf.GetContentTileDefinition(tile);
        return def.WGBedDepth >= 0.8f || def.WGSeabedTile != null && def.WGLiquidDepth >= 0.8f;
    }

    private void OnPreloaded(ref WGPlanetPreloadedEvent args)
    {
        if (TryComp<WGOceanLayerComponent>(args.Ground, out var sea) && !sea.Submerged &&
            TryComp<WGPlanetBoundsComponent>(args.Ground, out var bounds))
            PlaceSites(args.Ground, bounds.Centre, bounds.Radius);
    }

    /// <summary>Probe a few footprints near the centre. Isolated sites need no road planner or ocean mask.</summary>
    public void PlaceSites(EntityUid uid, Vector2 centre, float radius)
    {
        var sea = Comp<WGOceanLayerComponent>(uid);
        if (sea.Submerged || sea.Sites.Count != 0)
            return;
        var grid = Comp<MapGridComponent>(uid);
        var origin = centre.Floored();
        var nearby = new List<Entity<MapGridComponent>>();
        Vector2i? harbour = null;
        Vector2i? island = null;
        // Keep the south gates facing the landing zone. The mapped yard spans [-4,14) x [-5,10).
        foreach (var offset in sea.IslandOffsets)
        {
            var at = (centre + offset).Floored();
            if (offset.Length() + 13f >= radius)
                continue;
            if (!sea.Sites.ContainsKey("relay") && offset.Y >= sea.LandingRadius + 9f && Clear(at, 9, 8, false))
            {
                Place("relay", at - new Vector2i(5, 2));
                continue;
            }
            if (island == null && Clear(at, 3, 3, false))
                island = at;
        }

        if (sea.IslandOffsets.Length > 0 && !sea.Sites.ContainsKey("relay"))
            Log.Warning($"No dry comms outpost site near {centre} on {ToPrettyString(uid)}");

        for (var r = 0; r < radius - 13f && (harbour == null || island == null); r += 4)
        for (var x = -r; x <= r; x += 4)
        for (var y = -r; y <= r; y += 4)
        {
            if (Math.Abs(x) != r && Math.Abs(y) != r)
                continue;
            var at = origin + new Vector2i(x, y);
            if (harbour == null && Clear(at, 13, 6, true))
                harbour = at;
            if (island == null && Vector2.Distance(centre, at) >= sea.LandingRadius + 12f && Clear(at, 3, 3, false))
                island = at;
        }

        if (island is { } land)
            Place("shelter", land);
        if (harbour is not { } dock)
        {
            Log.Warning($"No deep harbour near {centre} on {ToPrettyString(uid)}");
            return;
        }
        Log.Info($"Neris harbour {dock}, island shelter {island}");
        Place("pontoon", dock);
        var below = sea.Other;
        var wreck = dock + new Vector2i(8, 0);
        _biome.WgLoadStairsLanding((below, Comp<BiomeComponent>(below), Comp<MapGridComponent>(below)), wreck);
        Place("wreck", wreck, under: true);
        var habitat = dock - new Vector2i(8, 0);
        _biome.WgLoadStairsLanding((below, Comp<BiomeComponent>(below), Comp<MapGridComponent>(below)), habitat);
        Place("habitat", habitat, under: true);

        // Encounter records cost no entities until a visitor arrives. The outer ring includes predators.
        Func<EntityCoordinates, bool> prepare = PrepareHabitat;
        for (var n = 0; n < 48; n++)
        {
            var angle = n * 2.399963f;
            var spot = (Vector2) dock + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (14f + n * 2.8f);
            if (Vector2.Distance(spot, centre) >= radius - 4f)
                continue;
            var depth = _water.SeabedViewDepth((uid, grid), spot.Floored());
            if (depth < 0.8f)
                continue;
            var table = n > 12 && depth >= 8f ? "WGNerisTrench" : "WGNerisFish";
            _fauna.AddEncounter(new EntityCoordinates(below, spot), table, prepare);
            if (n % 4 == 0)
                _fauna.AddEncounter(new EntityCoordinates(uid, spot), "WGNerisShoal", prepare);
        }

        bool Clear(Vector2i at, int width, int height, bool wet)
        {
            if (!Fits(at))
                return false;
            for (var dx = -width; dx <= width; dx++)
            for (var dy = -height; dy <= height; dy++)
            {
                if (!Fits(at + new Vector2i(dx, dy)))
                    return false;
            }
            nearby.Clear();
            _map.FindGridsIntersecting(Transform(uid).MapID, Box2.CenteredAround(at, new Vector2(width * 2 + 2, height * 2 + 2)),
                ref nearby, approx: true, includeMap: false);
            return nearby.Count == 0;

            bool Fits(Vector2i cell)
            {
                if (!_map.TryGetTile(grid, cell, out var tile) || tile.IsEmpty)
                    return false;
                var depth = _turf.GetContentTileDefinition(tile).WGLiquidDepth;
                return wet ? depth >= 1 : depth == 0;
            }
        }

        void Place(string name, Vector2i at, bool under = false)
        {
            var path = new ResPath(name == "relay" ? Outpost : $"/Maps/_WG/Liquids/{name}.yml");
            if (!_loader.TryLoadGrid(Transform(under ? sea.Other : uid).MapID, path, out var loaded, offset: at))
                return;

            var hull = loaded.Value.Owner;
            sea.Sites[name] = hull;
            var title = name == "relay" ? "wg-poi-comms-outpost" : $"wg-liquids-{name}";
            _meta.SetEntityName(hull, Loc.GetString(title));
            if (name == "relay" && TryComp<WGPlanetLayerComponent>(uid, out var layer) &&
                TryGetEntity(layer.Network, out var network) && TryComp<WGPlanetNetworkComponent>(network, out var planet))
            {
                var record = EnsureComp<WGPlanetPoiComponent>(uid);
                var site = at + new Vector2i(5, 2);
                record.Sites.Add(new WGPlanetPoiSite
                {
                    Name = title,
                    MapPath = Outpost,
                    Origin = at,
                    Bounds = new Box2i(at + new Vector2i(-4, -5), at + new Vector2i(14, 10)),
                    TileCount = _map.GetAllTiles(hull, loaded.Value.Comp).Count(),
                    Connection = WGPlanetPoiConnection.Isolated,
                    Expeditions = false,
                    Signal = _pois.SpawnSignal(uid, planet.OrbitMap, site, title),
                });
                record.NetworkReady = true;
            }
            var gravity = EnsureComp<GravityComponent>(hull);
            gravity.Enabled = true;
            gravity.Inherent = true;
            Dirty(hull, gravity);

            if (under)
                _flood.Wake(hull);
            if (name == "pontoon")
            {
                SpawnAttachedTo("WGLiftBag", new EntityCoordinates(hull, new Vector2(-0.5f, 1.5f)));
                SpawnAttachedTo("WGLifeJacket", new EntityCoordinates(hull, new Vector2(0.5f, 2.5f)));
                SpawnAttachedTo("ClothingShoesFlippers", new EntityCoordinates(hull, new Vector2(1.5f, 1.5f)));
            }
            RemComp<ShuttleComponent>(hull);
            EnsureComp<CEZMappingAnchorGridComponent>(hull);
            _physics.SetBodyType(hull, BodyType.Static);
        }
    }
}
