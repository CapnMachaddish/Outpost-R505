using Content.Server._DV.Planet;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Atmosphere;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Parallax;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Planets;
using Content.Shared.Light.Components;
using Content.Shared.Parallax;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Liquids;

/// <summary>Links a surface and streamed seabed on the same planet network.</summary>
[RegisterComponent]
public sealed partial class WGOceanLayerComponent : Component
{
    /// <summary>The other end of a dive or ascent.</summary>
    public EntityUid Other;

    /// <summary>Whether this layer lies below the ocean surface.</summary>
    public bool Submerged;

    /// <summary>Mirror surface edits on the linked natural bottom.</summary>
    public WGPlanetSurfacePrototype? AutoTerrain;

    /// <summary>Radius reserved for visiting hulls.</summary>
    public float LandingRadius;

    /// <summary>Shoreline extensions and offshore islands from the surface recipe.</summary>
    public System.Numerics.Vector2[] IslandOffsets = Array.Empty<System.Numerics.Vector2>();

    /// <summary>Local centre of the landing site on both maps.</summary>
    public System.Numerics.Vector2 LandingCentre;

    /// <summary>Fixed surface sea temperature in kelvin from the surface recipe, or null to follow the world's season.</summary>
    public float? SeaTemperature;

    /// <summary>Sea temperature in kelvin at trench depth and below.</summary>
    public float DeepTemperature = WGWaterTemperature.Deep;

    /// <summary>Named encounter grids on both layers.</summary>
    public readonly Dictionary<string, EntityUid> Sites = new();
}

/// <summary>Builds the underwater level through the planet network's lower-layer event.</summary>
public sealed partial class WGOceanSystem : EntitySystem
{
    [Dependency] private PlanetSystem _planet = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();
        InitializeDiving();
        InitializeSalvage();
        InitializeSinking();
        SubscribeLocalEvent<WGOceanLayerComponent, MapInitEvent>(OnOceanInit, after: new[] { typeof(BiomeSystem) });
        SubscribeLocalEvent<Content.Server._WG.Planets.Bounds.WGPlanetPreloadedEvent>(OnPreloaded);
        SubscribeLocalEvent<WGTerrainOpenTilesEvent>(OnOpenTiles);
        SubscribeLocalEvent<WGPlanetLowerLayersEvent>(OnLayers);
        SubscribeLocalEvent<WGPlanetNetworkBuiltEvent>(OnBuilt, before: new[] { typeof(WGTerrainAtmosphereSystem) });
        SubscribeLocalEvent<WGOceanLayerComponent, TileChangedEvent>(OnOceanPaint);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateSinking();
        RegrowBeds();
        UpdateSwimActions();
    }

    /// <summary>Lake replacements and seasonal ice share the surrounding terrain's atmosphere.</summary>
    private void OnOpenTiles(ref WGTerrainOpenTilesEvent args)
    {
        args.Tiles.Add("WGLake");
        args.Tiles.Add("WGLakeIce");
        args.Tiles.Add("WGPolarLake");
        args.Tiles.Add("WGPolarLakeIce");
        args.Tiles.Add("WGBloodLakeWater");
        args.Tiles.Add("WGBloodRiverWater");
    }

    private void OnLayers(ref WGPlanetLowerLayersEvent args)
    {
        if (args.Surface.Seabed is not { } seabed)
            return;
        var below = _planet.SpawnPlanet(seabed, runMapInit: false);
        _biome.SetSeed(below, Comp<BiomeComponent>(below), args.Surface.Seed ?? 0);
        EnsureComp<Content.Shared._WG.Liquids.WGSwimBelowComponent>(below);
        // Streamed terrain has no hull bounds. Index only player-built floors as they change.
        var flood = EnsureComp<WGFloodComponent>(below);
        flood.Seabed = true;
        flood.Reindex = false;
        var ocean = EnsureComp<WGOceanLayerComponent>(args.Ground);
        ocean.Other = below;
        var floor = EnsureComp<WGOceanLayerComponent>(below);
        if (args.Surface.AutomaticSeabed)
            ocean.AutoTerrain = floor.AutoTerrain = args.Surface;
        ocean.LandingCentre = floor.LandingCentre = args.Centre;
        ocean.LandingRadius = floor.LandingRadius = args.Surface.LandingIsland;
        ocean.IslandOffsets = floor.IslandOffsets = args.Surface.IslandOffsets;
        floor.Other = args.Ground;
        floor.Submerged = true;
        ocean.SeaTemperature = floor.SeaTemperature = args.Surface.SeaTemperature;
        ocean.DeepTemperature = floor.DeepTemperature = args.Surface.DeepSeaTemperature;
        args.Lower.Add(below);
    }

    /// <summary>Biome map init rebuilds the template before orbit copies it for radar.</summary>
    private void OnOceanInit(Entity<WGOceanLayerComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Submerged && ent.Comp.AutoTerrain != null)
            return;
        _biome.WgLandingIsland(ent.Owner, ent.Comp.LandingCentre, ent.Comp.LandingRadius, ent.Comp.Submerged, ent.Comp.IslandOffsets);
    }

    /// <summary>Mirror brush strokes on existing terrain without loading a chunk or overwriting a custom floor.</summary>
    private void OnOceanPaint(Entity<WGOceanLayerComponent> ent, ref TileChangedEvent args)
    {
        if (ent.Comp.Submerged)
            return;

        foreach (var change in args.Changes)
        {
            if (change.OldTile.IsEmpty || change.NewTile.IsEmpty)
                continue;

            var previous = _turf.GetContentTileDefinition(change.OldTile);
            var surface = _turf.GetContentTileDefinition(change.NewTile);
            if (previous.WGLiquidDepth < WGSwimming.MinimumDepth && surface.WGLiquidDepth >= WGSwimming.MinimumDepth)
                QueueUnsupported(_map.GridTileToLocal(ent, args.Entity.Comp, change.GridIndices), ent);

            var below = ent.Comp.Other;
            if (ent.Comp.AutoTerrain is not { } recipe || !TryComp<MapGridComponent>(below, out var grid))
                continue;
            var oldBed = previous.WGSeabedTile;
            var newBed = surface.WGSeabedTile;
            // Only the island brushes build foundations. Decks and other construction leave the column intact.
            if (surface.ID == recipe.BoundaryTile?.Id ||
                newBed == null && surface.ID is not ("WGBeachSand" or "FloorGrass"))
                continue;

            var at = change.GridIndices;
            if (_map.TryGetTile(grid, at, out var current) && !current.IsEmpty)
            {
                var existing = _turf.GetContentTileDefinition(current);
                if (oldBed is { } expected ? existing.ID != expected.Id :
                    existing.ID != "WGIslandBase" && existing.WGBedDepth <= 0f)
                    continue;
            }

            var bed = _proto.Index(newBed ?? "WGIslandBase");
            _map.SetTile(below, grid, at, new Tile(bed.TileId, variant: (byte) (change.NewTile.Variant % bed.Variants)));
        }
    }

    private void OnBuilt(ref WGPlanetNetworkBuiltEvent args)
    {
        if (args.Surface.Seabed is not { } seabed || !TryComp<WGOceanLayerComponent>(args.Ground, out var surface))
            return;
        var level = surface.Other;
        if (args.Surface.AutomaticSeabed)
            _biome.WgDeriveSeabed((level, Comp<BiomeComponent>(level)), Comp<BiomeComponent>(args.Ground));
        _atmos.SetMapAtmosphere(level, false, _proto.Index(seabed).Atmosphere);
        RemComp<LightCycleComponent>(level);
        RemComp<SunShadowComponent>(level);
        RemComp<SunShadowCycleComponent>(level);
        RemComp<ParallaxComponent>(level);
        var roof = EnsureComp<RoofComponent>(level);
        roof.Color = Color.FromHex("#628CA4");
        Dirty(level, roof);
    }
}
